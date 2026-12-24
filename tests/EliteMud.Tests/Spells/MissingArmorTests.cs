using System.Text.Json.Nodes;
using EliteMud.Application.Affects;
using EliteMud.Application.Session;
using EliteMud.Application.Spells;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;
using Microsoft.Extensions.Logging.Testing;

namespace EliteMud.Tests.Spells;

/// <summary>
/// Scenario 2 of docs/intents/42-unusable-affects-dropped.md: armor taken out of a copy of the spell files, or broken
/// there, through the rules, spell registry and definition lookup startup builds. The game starts; a saved armor is
/// dropped, and has to be cast again once the content has it.
/// </summary>
public sealed class MissingArmorTests : IDisposable
{
    private const string SavedArmor = """{"Source":{"Kind":"spell","Id":1},"Hours":11,"Level":10,"Origin":{"Kind":"cast","Id":1}}""";

    private readonly BuffFixture _fixture = new();
    private readonly EffectiveStats _stats = new(RulesContent.Empty);

    public void Dispose() => _fixture.Dispose();

    /// <summary>
    /// The warning names a spell whose file is broken, in its effect, which is refused when bound, or in a field of the
    /// spell, which leaves the file out when read. Of one with no file only the number is known.
    /// </summary>
    [Theory]
    [InlineData("effect", "spell 1 'armor'")]
    [InlineData("malformed field", "spell 1 'armor'")]
    [InlineData("misspelled field", "spell 1 'armor'")]
    [InlineData("target", "spell 1 'armor'")]
    [InlineData("no file", "spell 1")]
    public async Task WithoutArmor_TheGameStarts_AndASavedArmorIsDropped_UntilItIsCastAgain(string wrong, string named)
    {
        var file = SpellTree.Shipped();
        switch (wrong)
        {
            case "effect":
                file.Spell(1)["effects"]![0]!["modifiers"]![0]!["stat"] = "luck";
                break;
            case "malformed field":
                file.Spell(1)["manaCost"] = new JsonObject();
                break;
            case "misspelled field":
                file.Spell(1)["manaCots"] = 8;
                break;
            case "target":
                file.Spell(1)["targetType"] = "Nobody";
                break;
            default:
                file.Remove(1);
                break;
        }

        var content = _fixture.Folder(file, skills: true);

        var rules = ServerBootstrap.BuildRules(content);
        var withoutArmor = AffectDefinitions.Of(rules.SpellRegistry);

        Assert.Null(rules.SpellRegistry.Find("armor"));
        Assert.NotNull(rules.SpellRegistry.Find("bless"));
        Assert.Null(withoutArmor.Find(TestAffects.ArmorSource));
        Assert.Empty(ServerBootstrap.CheckFormulas(rules.Formulas, rules.SkillRegistry, rules.SpellRegistry,
            RulesContentLoader.Load(Path.Combine(RealWorld.RepositoryRoot, "content")).Rules));

        var character = BuffFixture.Character(
            $$"""{"Version":2,"Affects":[{"Source":{"Kind":"spell","Id":3},"Hours":2,"Level":10},{{SavedArmor}}]}""");
        character.WithSpell(1, 80);
        var log = new FakeLogger();
        var player = CharacterMapper.ToPlayerState(character, 7, _fixture.World, withoutArmor, log);
        Assert.Equal(
            [$"[Load] Character 7 'Hero': Affects[1] ({named}) is an affect the game can't use now; dropped; " +
             $"it held: {SavedArmor}"],
            log.Collector.GetSnapshot().Select(record => record.Message));
        Assert.Equal(0, _stats.Breakdown<ArmorClass>(player).Affects);

        var game = _fixture.Game(ContentLoader.LoadSpells(content).ToDictionary());
        var hero = _fixture.Join(game, player);
        for (var tick = 0; tick < 3; tick++)
        {
            game.Regenerate();
        }

        Assert.Equal(["You feel less righteous."], hero.Lines());
        Assert.Empty(player.Affects);
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        Assert.Null(character.Affects);
        game.Leave(hero);

        // The content has armor again
        var real = ServerBootstrap.BuildRules(Path.Combine(RealWorld.RepositoryRoot, "content"));
        log = new FakeLogger();
        var back = CharacterMapper.ToPlayerState(
            character, 7, _fixture.World, AffectDefinitions.Of(real.SpellRegistry), log);
        var mended = _fixture.Game();
        var again = _fixture.Join(mended, back);

        Assert.Empty(log.Collector.GetSnapshot());
        Assert.Empty(back.Affects);
        Assert.Equal((100, 80), (back.Mana, back.GetSpell(new SpellId(1))));
        Assert.Empty(back.GetAllSpellgainTimes());
        Assert.Empty(again.Lines());

        await mended.Type(again, "cast 'armor'");

        var armor = Assert.Single(back.Affects);
        Assert.Equal((24, 10, AffectOrigin.Cast(new SpellId(1))), (armor.DurationHours, armor.InvocationLevel, armor.Origin));
        Assert.Equal(-20, _stats.Breakdown<ArmorClass>(back).Affects);
    }

    /// <summary>An armor entry the last version had retired isn't restored, and the next save no longer has it.</summary>
    [Fact]
    public void ARetiredArmor_IsDropped()
    {
        var character = BuffFixture.Character(
            $$$"""{"Version":2,"Affects":[],"Retired":{"Affects":[{{{SavedArmor}}}]}}""");
        var log = new FakeLogger();

        var player = CharacterMapper.ToPlayerState(character, 7, _fixture.World, TestAffects.Definitions, log);

        Assert.Empty(player.Affects);
        Assert.Contains(SavedArmor, Assert.Single(log.Collector.GetSnapshot()).Message);
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        Assert.Null(character.Affects);
    }
}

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
/// Scenario 6 of docs/intents/25-armor-and-bless.md: armor taken out of a copy of the spell file, through the rules,
/// spell registry and definition lookup startup builds. The game starts; a saved armor waits, frozen, until the content
/// has it again.
/// </summary>
public sealed class MissingArmorTests : IDisposable
{
    private const string SavedArmor = """{"Source":{"Kind":"spell","Id":1},"Hours":11,"Level":10,"Origin":{"Kind":"cast","Id":1}}""";

    private readonly BuffFixture _fixture = new();
    private readonly EffectiveStats _stats = new(RulesContent.Empty);

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public void WithoutArmor_TheGameStarts_AndASavedArmorWaits_UntilItIsBack()
    {
        var file = BuffFixture.SpellsFile();
        file["spells"]!.AsArray().Remove(BuffFixture.Spell(file, 1));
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
        character.Spells = """{"1":80}""";
        var log = new FakeLogger();
        var player = CharacterMapper.ToPlayerState(character, 7, _fixture.World, withoutArmor, log);
        Assert.Equal(
            ["[Load] Character 7 'Hero': Affects[1] (spell 1) is an affect the game doesn't have now; kept as it was, " +
             "granting nothing, with its 11 hours"],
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
        Assert.Equal($$"""{"Version":2,"Affects":[{{SavedArmor}}]}""", character.Affects);
        game.Leave(hero);
        CharacterMapper.UpdateCharacterFromPlayerState(character,
            CharacterMapper.ToPlayerState(character, 7, _fixture.World, withoutArmor, new FakeLogger()));
        Assert.Equal($$"""{"Version":2,"Affects":[{{SavedArmor}}]}""", character.Affects);

        // The content has armor again
        var real = ServerBootstrap.BuildRules(Path.Combine(RealWorld.RepositoryRoot, "content"));
        log = new FakeLogger();
        var back = CharacterMapper.ToPlayerState(
            character, 7, _fixture.World, AffectDefinitions.Of(real.SpellRegistry), log);
        var again = _fixture.Join(_fixture.Game(), back);

        Assert.Empty(log.Collector.GetSnapshot());
        var armor = Assert.Single(back.Affects);
        Assert.Equal((11, 10, AffectOrigin.Cast(new SpellId(1))), (armor.DurationHours, armor.InvocationLevel, armor.Origin));
        Assert.Equal(-20, _stats.Breakdown<ArmorClass>(back).Affects);
        Assert.Equal((100, 80), (back.Mana, back.GetSpell(new SpellId(1))));
        Assert.Empty(back.GetAllSpellgainTimes());
        Assert.Empty(again.Lines());
    }

    /// <summary>
    /// A retired armor entry stays retired when armor is back: kept as it was, never restored, though nothing of armor
    /// is on.
    /// </summary>
    [Fact]
    public void ARetiredArmor_StaysRetired_WhenArmorIsBack()
    {
        var character = BuffFixture.Character(
            $$$"""{"Version":2,"Affects":[],"Retired":{"Affects":[{{{SavedArmor}}}]}}""");
        var log = new FakeLogger();

        var player = CharacterMapper.ToPlayerState(character, 7, _fixture.World, TestAffects.Definitions, log);

        Assert.Empty(player.Affects);
        Assert.Contains(log.Collector.GetSnapshot(), record => record.Message.Contains("1 retired entry"));
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        Assert.Contains(SavedArmor, character.Affects);
        Assert.Empty(CharacterMapper.ToPlayerState(character, 7, _fixture.World, TestAffects.Definitions,
            new FakeLogger()).Affects);
    }
}

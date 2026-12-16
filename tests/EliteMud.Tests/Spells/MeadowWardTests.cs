using EliteMud.Application.Affects;
using EliteMud.Application.Session;
using EliteMud.Application.Spells;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.Logging.Testing;

namespace EliteMud.Tests.Spells;

/// <summary>
/// Scenario 1 of docs/intents/25-armor-and-bless.md: a builder copies bless to spell 998, Meadow Ward, in a copy of the
/// content, with one bonus of +3 damroll, messages of its own, a duration of 4 and no renewal written. It goes the
/// whole way through the real game with no class of its own.
/// </summary>
public sealed class MeadowWardTests : IDisposable
{
    private const string MeadowWard = """
        {
          "kind": "apply_affect",
          "duration": 4,
          "modifiers": [{ "stat": "damroll", "modifier": 3 }],
          "messages": {
            "recipient": "You feel the meadow guarding you.",
            "wearOff": "The meadow {lets you go^forgets you}."
          }
        }
        """;

    private static readonly AffectSource Ward = AffectSource.Spell(new SpellId(998));

    private readonly BuffFixture _fixture = new();
    private readonly EffectiveStats _stats = new(RulesContent.Empty);

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task MeadowWard_IsCheckedGrantedCastRenewedSavedAndWornOff_BesideBless()
    {
        var file = BuffFixture.SpellsFile();
        BuffFixture.CopyOfBless(file, 998, "meadow ward", MeadowWard);
        var content = _fixture.Folder(file, skills: true);

        // What startup and --validate check
        var rules = ServerBootstrap.BuildRules(content);
        Assert.NotNull(rules.SpellRegistry.Find("meadow ward"));
        Assert.Empty(ServerBootstrap.CheckFormulas(rules.Formulas, rules.SkillRegistry, rules.SpellRegistry,
            RulesContentLoader.Load(Path.Combine(RealWorld.RepositoryRoot, "content")).Rules));

        var game = _fixture.Game(ContentLoader.LoadSpells(content).ToDictionary(), admin: true);
        var immortal = _fixture.Player(game, "Immortal", 10, 3);
        var hero = immortal.Context.Player;
        var guard = _fixture.Guard();

        await game.Type(immortal, "setspell 998 100");
        Assert.Equal(["You set your 'meadow ward' spell to 100%."], immortal.Lines());

        await game.Type(immortal, "cast 'meadow ward'");
        Assert.Equal(["You feel the meadow guarding you."], immortal.Lines());
        Assert.Equal((92, 1), (hero.Mana, hero.WaitState));
        Assert.Equal((4, 3), (Assert.Single(hero.Affects).DurationHours, _stats.Breakdown<Damroll>(hero).Affects));

        hero.WaitState = 0;
        await game.Type(immortal, "cast 'bless'");
        hero.WaitState = 0;
        await game.Type(immortal, "cast 998 guard");
        Assert.Equal(["You feel righteous.", "You cast meadow ward on a guard."], immortal.Lines());
        Assert.Equal([Ward, TestAffects.BlessSource], hero.Affects.Select(affect => affect.Source));
        Assert.Equal((3, 2), (_stats.Breakdown<Damroll>(hero).Affects, _stats.Breakdown<Hitroll>(hero).Affects));
        Assert.Equal((4, 3), (Assert.Single(guard.Affects).DurationHours, _stats.Breakdown<Damroll>(guard).Affects));

        game.Regenerate();
        game.Regenerate();
        hero.WaitState = 0;
        await game.Type(immortal, "cast 998");

        Assert.Equal(["You feel the meadow guarding you."], immortal.Lines());
        Assert.Equal([TestAffects.BlessSource, Ward], hero.Affects.Select(affect => affect.Source));
        Assert.Equal([4, 3], hero.Affects.Select(affect => affect.DurationHours)); // bless as it was, and (2 + 4) / 2
        Assert.Equal(3, _stats.Breakdown<Damroll>(hero).Affects);

        var character = BuffFixture.Character(null);
        CharacterMapper.UpdateCharacterFromPlayerState(character, hero);
        Assert.Equal(
            """{"Version":2,"Affects":[{"Source":{"Kind":"spell","Id":3},"Hours":4,"Level":10,"Origin":{"Kind":"cast","Id":3}},""" +
            """{"Source":{"Kind":"spell","Id":998},"Hours":3,"Level":10,"Origin":{"Kind":"cast","Id":998}}]}""",
            character.Affects);
        game.Leave(immortal);

        var log = new FakeLogger();
        var loaded = CharacterMapper.ToPlayerState(
            character, 8, _fixture.World, AffectDefinitions.Of(game.Service<SpellRegistry>()), log);
        var back = _fixture.Join(game, loaded);
        Assert.Empty(log.Collector.GetSnapshot());
        Assert.Equal((3, 2), (_stats.Breakdown<Damroll>(loaded).Affects, _stats.Breakdown<Hitroll>(loaded).Affects));
        Assert.Equal([4, 3], loaded.Affects.Select(affect => affect.DurationHours));

        for (var tick = 0; tick < 3; tick++)
        {
            game.Regenerate();
        }

        Assert.Equal(3, _stats.Breakdown<Damroll>(loaded).Affects);
        Assert.Empty(back.Lines());
        game.Regenerate();

        Assert.Equal(["The meadow forgets you."], back.Lines());
        Assert.Equal(TestAffects.BlessSource, Assert.Single(loaded.Affects).Source);
        Assert.Equal(0, _stats.Breakdown<Damroll>(loaded).Affects);
        Assert.Empty(guard.Affects);
    }

    /// <summary>
    /// What Meadow Ward needed: content. No class has its number or name, and the spells written as classes are the
    /// three that do damage.
    /// </summary>
    [Fact]
    public void NoSpellClass_IsWrittenForABuff()
    {
        var written = typeof(ISpellHandler).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(ISpellHandler).IsAssignableFrom(type))
            .Select(type => type.Name)
            .Order();

        Assert.Equal(["BurningHandsSpell", "EffectSpell", "LightningBoltSpell", "MagicMissileSpell"], written);
        // Read as syntax, in the sources written by hand: the build's own files (obj/) hold a commit's hash
        var separator = Path.DirectorySeparatorChar;
        var tokens = Directory.GetFiles(Path.Combine(RealWorld.RepositoryRoot, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(source => !source.Contains($"{separator}obj{separator}") && !source.Contains($"{separator}bin{separator}"))
            .SelectMany(source => CSharpSyntaxTree.ParseText(File.ReadAllText(source)).GetRoot().DescendantTokens());
        Assert.DoesNotContain(tokens, token =>
            (token.IsKind(SyntaxKind.NumericLiteralToken) && token.ValueText == "998")
            || (token.IsKind(SyntaxKind.StringLiteralToken)
                && token.ValueText.Contains("meadow ward", StringComparison.OrdinalIgnoreCase)));
    }
}

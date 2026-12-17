using System.Text.Json.Nodes;
using EliteMud.Application.Affects;
using EliteMud.Application.Effects;
using EliteMud.Application.Session;
using EliteMud.Application.Spells;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Server;
using EliteMud.Tests.Server;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace EliteMud.Tests.Spells;

/// <summary>
/// apply_affect as content writes it (docs/intents/25-armor-and-bless.md): which renewal a recast asks, the content
/// written before effects, a balance change for saves already out there, and what a builder can get wrong.
/// </summary>
public sealed class BuffContentTests : IDisposable
{
    private const int Armor = 1;
    private const int Bless = 3;
    private const string Unknown = "Sim Sala Bim Bam Bom???";
    private const string Placeholder = "@effect@";

    private readonly BuffFixture _fixture = new();
    private readonly EffectiveStats _stats = new(RulesContent.Empty);

    public void Dispose() => _fixture.Dispose();

    // ===== Scenario 3: the renewal policy =====

    /// <summary>
    /// A policy of the test's own, named by the content, is the one a recast asks, once, and only a recast: not a
    /// fresh cast, a failed one, a removal, an expiry or a restore. What it says is the time left.
    /// </summary>
    [Fact]
    public async Task TheRenewalTheContentNames_IsAskedOnce_AndOnlyByARecast()
    {
        var fresh = new FreshRenewal();
        var file = BuffFixture.SpellsFile();
        BuffFixture.CopyOfBless(file, 998, "test blessing", """
            {"kind": "apply_affect", "duration": 6, "renewal": "fresh",
             "modifiers": [{"stat": "hitroll", "modifier": 2}]}
            """);
        var game = _fixture.Game(_fixture.Spells(file),
            renewals: GameEffects.Renewals().Add("fresh", fresh));
        var hero = _fixture.Player(game, "Hero", 10, 998);
        var player = hero.Context.Player;
        var blessing = AffectSource.Spell(new SpellId(998));

        await game.Type(hero, "cast 998");
        player.WaitState = 0;
        player.SetSpell(new SpellId(998), 10); // the dice are 50: lost concentration
        await game.Type(hero, "cast 998");
        player.SetSpell(new SpellId(998), 100);
        Assert.Equal(6, Assert.Single(player.Affects).DurationHours);
        Assert.Equal(0, fresh.Calls);

        var character = BuffFixture.Character(null);
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        var restored = CharacterMapper.ToPlayerState(character, 9, _fixture.World,
            AffectDefinitions.Of(game.Service<SpellRegistry>()), new FakeLogger());
        Assert.Equal(6, Assert.Single(restored.Affects).DurationHours);
        Assert.True(player.RemoveAffect(blessing));
        player.WaitState = 0;
        await game.Type(hero, "cast 998");
        for (var tick = 0; tick < 7; tick++)
        {
            game.Regenerate();
        }

        Assert.Empty(player.Affects);
        Assert.Equal(0, fresh.Calls);

        player.WaitState = 0;
        await game.Type(hero, "cast 998");
        player.Affects[0].DurationHours = 2;
        player.WaitState = 0;
        await game.Type(hero, "cast 998");

        Assert.Equal(1, fresh.Calls);
        Assert.Equal(6, Assert.Single(player.Affects).DurationHours);
    }

    /// <summary>
    /// The default, average, is checked when the kind is added, even when every spell names another policy: a game
    /// without it doesn't start.
    /// </summary>
    [Fact]
    public void ADefaultPolicyTheGameHasnt_StopsTheCatalog_EvenWhenContentNamesAnother()
    {
        var renewals = new RenewalPolicies().Add("fresh", new FreshRenewal());
        var catalog = new EffectCatalog(new FormulaEvaluator());

        var error = Assert.Throws<InvalidOperationException>(() =>
            catalog.Add(new ApplyAffectEffect(renewals), new ApplyAffectHandler()));

        Assert.Equal("Effect kind 'apply_affect' has a default content couldn't have: " +
                     "renewal (apply_affect) is 'average'; it takes one of: fresh", error.Message);
    }

    /// <summary>A renewal policy is added once by its name.</summary>
    [Fact]
    public void APolicyAddedTwice_IsRefused()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            GameEffects.Renewals().Add("average", new AverageRenewal()));

        Assert.Equal("Renewal policy 'average' is added twice.", error.Message);
    }

    /// <summary>Average rounds down, and counts past int without overflowing.</summary>
    [Theory]
    [InlineData(2, 6, 4)]
    [InlineData(1, 6, 3)]
    [InlineData(0, 6, 3)]
    [InlineData(int.MaxValue, int.MaxValue, int.MaxValue)]
    public void Average_RoundsDown_WithoutOverflow(int left, int fresh, int renewed) =>
        Assert.Equal(renewed, new AverageRenewal().Renew(left, fresh));

    // ===== Binding: one definition per spell =====

    /// <summary>What the cast gives and what a save is restored by are the same definition, made once.</summary>
    [Theory]
    [InlineData(Armor)]
    [InlineData(Bless)]
    public void TheCastAndTheSave_ShareOneDefinition(int id)
    {
        var registry = _fixture.Game().Service<SpellRegistry>();
        var spell = registry.Find(id.ToString())!;

        Assert.Same(spell.Affect, AffectDefinitions.Of(registry).Find(AffectSource.Spell(new SpellId(id))));
        Assert.Same(spell.Affect, registry.Find(id.ToString())!.Affect);
    }

    // ===== Scenario 5: compatibility and balance =====

    /// <summary>
    /// Armor and bless written as before effects, with the old formulas or none, give what they give now: their
    /// formulas are read where they were written.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheOldWay_GivesTheSame(bool formulas)
    {
        var file = OldFile(formulas);
        var spells = _fixture.Spells(file);
        var game = _fixture.Game(spells);
        var hero = _fixture.Player(game, "Hero", 10, Armor, Bless);
        var player = hero.Context.Player;

        await game.Type(hero, "cast 'armor'");
        player.WaitState = 0;
        await game.Type(hero, "cast 'bless'");

        Assert.Equal(["You feel someone protecting you.", "You feel righteous."], hero.Lines());
        Assert.Equal([24, 6], player.Affects.Select(affect => affect.DurationHours));
        Assert.Equal([("armor_class", -20)], TestAffects.Bonuses(player.Affects[0]));
        Assert.Equal([("hitroll", 2), ("saving_magic", 5)], TestAffects.Bonuses(player.Affects[1]));
        Assert.Equal(formulas
                ? ["armor.mechanics.durationFormula", "armor.mechanics.armorClassBonusFormula", "bless.mechanics.durationFormula",
                    "bless.mechanics.hitrollBonusFormula", "bless.mechanics.savingMagicBonusFormula"]
                : [],
            new[] { Armor, Bless }.SelectMany(id =>
                ((IFormulaSource)game.Service<SpellRegistry>().Find(id.ToString())!).FormulaSlots
                .Select(slot => slot.Name)));

        for (var tick = 0; tick < 7; tick++)
        {
            game.Regenerate();
        }

        Assert.Equal(["You feel less righteous."], hero.Lines());
    }

    /// <summary>An old formula that isn't Lua stops the server, named where it was written.</summary>
    [Fact]
    public void ABrokenOldFormula_StopsTheServer_NamingItsField()
    {
        var file = OldFile(formulas: true);
        BuffFixture.Spell(file, Armor)["mechanics"]!["armorClassBonusFormula"] = "return level +";
        var rules = ServerBootstrap.BuildRules(_fixture.Folder(file, skills: true));

        var error = Assert.Single(CheckFormulas(rules));

        Assert.Contains("armor.mechanics.armorClassBonusFormula", error);
        Assert.Contains("syntax error", error);
    }

    /// <summary>
    /// Armor made −30 in a copy of the content: a save of armor with 11 hours left, from before, is −30 from login, 12
    /// ticks, the last at 0, without a line on login. The definition is the content's, not a copy in the save.
    /// </summary>
    [Fact]
    public void ABalanceChange_ReachesTheSavesThatAreOut()
    {
        var file = BuffFixture.SpellsFile();
        BuffFixture.Spell(file, Armor)["effects"]![0]!["modifiers"]![0]!["modifier"] = -30;
        var game = _fixture.Game(_fixture.Spells(file));
        var character = BuffFixture.Character("""
            {"Version":2,"Affects":[{"Source":{"Kind":"spell","Id":1},"Hours":11,"Level":10,"Origin":{"Kind":"cast","Id":1}}]}
            """);
        var log = new FakeLogger();
        var hero = _fixture.Join(game, CharacterMapper.ToPlayerState(character, 7, _fixture.World,
            AffectDefinitions.Of(game.Service<SpellRegistry>()), log));
        var player = hero.Context.Player;

        Assert.Empty(log.Collector.GetSnapshot());
        Assert.Empty(hero.Lines());
        for (var tick = 0; tick < 11; tick++)
        {
            game.Regenerate();
            Assert.Equal(-30, _stats.Breakdown<ArmorClass>(player).Affects);
        }

        Assert.Equal(0, Assert.Single(player.Affects).DurationHours);
        Assert.Empty(hero.Lines());

        game.Regenerate();

        Assert.Empty(player.Affects);
        Assert.Equal(["You feel less armored."], hero.Lines());
    }

    // ===== Scenario 7: builder errors =====

    /// <summary>
    /// Armor written wrong in a copy of the content: armor can't be cast or set, a bonus written right beside it
    /// grants nothing, the warning names the spell, the place and why, and bless and the cures still work.
    /// </summary>
    [Theory]
    [InlineData("""{"kind": "apply_affect", "duration": 24, "modifiers": {"stat": "armor_class", "modifier": -20}}""",
        "effects[0].modifiers (apply_affect) is an object; it takes a list of one or more, each an object with stat and modifier")]
    [InlineData("""{"kind": "apply_affect", "duration": 24, "modifiers": []}""",
        "effects[0].modifiers (apply_affect) is an empty list; it takes a list of one or more, each an object with stat and modifier")]
    [InlineData("""{"kind": "apply_affect", "duration": 24, "modifiers": [{"stat": "armor_class", "modifier": -20}, null]}""",
        "effects[0].modifiers[1] (apply_affect) is null; it takes an object with stat and modifier")]
    [InlineData("""{"kind": "apply_affect", "duration": 24, "duration": 12, "modifiers": [{"stat": "armor_class", "modifier": -20}]}""",
        "effects[0] (apply_affect) has duration twice")]
    [InlineData("""{"kind": "apply_affect", "duration": 24, "modifiers": [{"stat": "armor_class", "modifier": -20}, {"stat": "luck", "modifier": 1}]}""",
        "effects[0].modifiers[1].stat (apply_affect) is 'luck', which is no stat")]
    [InlineData("""{"kind": "apply_affect", "duration": 24, "modifiers": [{"stat": "armor_class", "modifier": -20}, {"stat": "to_hit", "modifier": 1}]}""",
        "effects[0].modifiers[1].stat (apply_affect) is 'to_hit', a stat nothing can change")]
    [InlineData("""{"kind": "apply_affect", "duration": 24, "renewal": "sum", "modifiers": [{"stat": "armor_class", "modifier": -20}]}""",
        "effects[0].renewal (apply_affect) is 'sum'; it takes one of: average")]
    [InlineData("""{"kind": "apply_affect", "duration": -1, "modifiers": [{"stat": "armor_class", "modifier": -20}]}""",
        "effects[0].duration (apply_affect) is -1; it takes a whole number of at least 0, or a formula of level")]
    [InlineData("""{"kind": "apply_affect", "duration": 2.5, "modifiers": [{"stat": "armor_class", "modifier": -20}]}""",
        "effects[0].duration (apply_affect) is 2.5, which isn't a whole number")]
    [InlineData("""{"kind": "apply_affect", "modifiers": [{"stat": "armor_class", "modifier": -20}]}""",
        "effects[0] (apply_affect) has no duration, the game hours it lasts, the hour it comes to 0 its last")]
    [InlineData("""{"kind": "apply_affect", "duration": 24, "modifiers": [{"stat": "armor_class"}]}""",
        "effects[0].modifiers[0] (apply_affect) has no modifier, the amount it changes the stat by, at the level it is given at")]
    [InlineData("""{"kind": "apply_affect", "duration": 24, "modifiers": [{"stat": "armor_class", "modifier": -20}], "messages": {"recipient": 7}}""",
        "effects[0].messages.recipient (apply_affect) is 7; it takes text")]
    public async Task ABuilderError_LeavesArmorOut_AndSaysWhereAndWhy(string effect, string why)
    {
        var file = BuffFixture.SpellsFile();
        BuffFixture.Spell(file, Armor)["effects"] = new JsonArray(Placeholder);
        var game = _fixture.Game(ContentLoader.LoadSpells(RawFolder(file, effect)).ToDictionary(), admin: true);

        await AssertArmorIsOut(game, $"{why}. Neither cast nor setspell offers it.");
    }

    /// <summary>Effects and an old formula of a timed affect, both written: neither wins.</summary>
    [Theory]
    [InlineData("durationFormula")]
    [InlineData("armorClassBonusFormula")]
    public async Task EffectsAndAnOldFormula_LeaveArmorOut(string field)
    {
        var file = BuffFixture.SpellsFile();
        BuffFixture.Spell(file, Armor)["mechanics"]![field] = "return 24";
        var game = _fixture.Game(_fixture.Spells(file), admin: true);

        await AssertArmorIsOut(game,
            $"it has effects and a mechanics.{field}, the old way to write a timed affect; keep one. " +
            "Neither cast nor setspell offers it.");
    }

    /// <summary>
    /// Armor written the old way with a healingFormula too: neither a heal nor armor wins, as when armor was a class.
    /// </summary>
    [Fact]
    public async Task AnOldBuff_WithAHealingFormula_LeavesArmorOut()
    {
        var file = BuffFixture.SpellsFile();
        var armor = BuffFixture.Spell(file, Armor);
        armor.Remove("effects");
        armor["mechanics"] = JsonNode.Parse(
            """{"durationFormula": "return 24", "armorClassBonusFormula": "return -20", "healingFormula": "return 7"}""");
        var game = _fixture.Game(_fixture.Spells(file), admin: true);

        await AssertArmorIsOut(game,
            "it has a mechanics.healingFormula and a mechanics.durationFormula, two ways to write what it does; " +
            "keep one. Neither cast nor setspell offers it.");
    }

    /// <summary>
    /// Startup and --validate check the same: a builder error leaves the spell out with a warning and the server
    /// starts; a formula that isn't Lua stops it.
    /// </summary>
    [Fact]
    public void StartupAndValidate_TellAnErrorFromABrokenFormula()
    {
        var wrong = BuffFixture.SpellsFile();
        BuffFixture.Spell(wrong, Armor)["effects"]![0]!["modifiers"]![0]!["stat"] = "luck";
        var broken = BuffFixture.SpellsFile();
        BuffFixture.Spell(broken, Armor)["effects"]![0]!["duration"] = "return level +";

        var left = ServerBootstrap.BuildRules(_fixture.Folder(wrong, skills: true));
        var stopped = ServerBootstrap.BuildRules(_fixture.Folder(broken, skills: true));

        Assert.Null(left.SpellRegistry.Find("armor"));
        Assert.Empty(CheckFormulas(left));
        Assert.NotNull(stopped.SpellRegistry.Find("armor"));
        Assert.Contains("armor.effects[0].duration", Assert.Single(CheckFormulas(stopped)));
    }

    private async Task AssertArmorIsOut(TestGame game, string why)
    {
        var hero = _fixture.Player(game, "Hero", 10, Armor, Bless);
        var player = hero.Context.Player;

        await game.Type(hero, "cast 'armor'");
        await game.Type(hero, "setspell armor 50");
        player.WaitState = 0;
        await game.Type(hero, "cast 'bless'");

        Assert.Equal([Unknown, "Unknown spell: armor"], hero.Lines().Take(2));
        Assert.Equal([TestAffects.BlessSource], player.Affects.Select(affect => affect.Source));
        Assert.Equal(100 - 8, player.Mana);
        Assert.Equal($"Spell 1 'armor' can't be cast: {why}", Assert.Single(
            game.Log.GetSnapshot(), record => record.Level == LogLevel.Warning).Message);
    }

    /// <summary>The content's spells, with armor and bless as they were written before effects.</summary>
    private static JsonObject OldFile(bool formulas)
    {
        var file = BuffFixture.SpellsFile();
        foreach (var (id, mechanics) in new[]
                 {
                     (Armor, """{"durationFormula": "return 24", "armorClassBonusFormula": "return -20"}"""),
                     (Bless, """{"durationFormula": "return 6", "hitrollBonusFormula": "return 2", "savingMagicBonusFormula": "return 5"}""")
                 })
        {
            var spell = BuffFixture.Spell(file, id);
            spell.Remove("effects");
            spell["mechanics"] = formulas ? JsonNode.Parse(mechanics) : new JsonObject();
        }

        return file;
    }

    /// <summary>A content folder with the effect written as given, which a JSON object couldn't hold.</summary>
    private string RawFolder(JsonObject file, string effect)
    {
        var folder = _fixture.Folder(file);
        var path = Path.Combine(folder, "spells", "spells.json");
        File.WriteAllText(path, File.ReadAllText(path).Replace($"\"{Placeholder}\"", effect));
        return folder;
    }

    private static IReadOnlyList<string> CheckFormulas(ServerBootstrap.LoadedRules rules) =>
        ServerBootstrap.CheckFormulas(rules.Formulas, rules.SkillRegistry, rules.SpellRegistry,
            RulesContentLoader.Load(Path.Combine(RealWorld.RepositoryRoot, "content")).Rules);

    /// <summary>A test's own policy: the fresh time, counting the times it is asked.</summary>
    private sealed class FreshRenewal : IRenewalPolicy
    {
        public int Calls { get; private set; }

        public int Renew(int left, int fresh)
        {
            Calls++;
            return fresh;
        }
    }
}

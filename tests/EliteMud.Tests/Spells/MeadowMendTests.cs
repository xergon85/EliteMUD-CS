using System.Text.Json.Nodes;
using EliteMud.Application.Effects;
using EliteMud.Application.Session;
using EliteMud.Application.Spells;
using EliteMud.Application.World;
using EliteMud.Data.Entities;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Server;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;

namespace EliteMud.Tests.Spells;

/// <summary>
/// Meadow Mend, spell 999, is a copy of cure light made in the content alone: its one effect is a heal, and no spell
/// class has its number. It is only in these tests.
/// </summary>
public sealed class MeadowMendTests : IDisposable
{
    private const int Yard = 1;
    private const string Unknown = "Sim Sala Bim Bam Bom???";

    private const string TheSeven = "Available spells: armor (1), bless (3), burning hands (5), cure critic (15), " +
                                    "cure light (16), lightning bolt (30), magic missile (32)";

    private static readonly SpellId MeadowMend = new(999);
    private static readonly DateTime Time = new(2026, 1, 23, 12, 34, 56, DateTimeKind.Utc);

    private readonly List<IDisposable> _disposables = new();
    private readonly List<string> _folders = new();
    private readonly WorldState _world;
    private int _ids;

    public MeadowMendTests()
    {
        var rooms = new[] { new RoomDefinition(Yard, "Yard", "Gravel.", new List<ExitDefinition>()) };
        _world = new WorldState(
            new WorldDefinition(rooms.ToDictionary(room => room.Id)),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            rooms.ToDictionary(room => room.Id, _ => new List<MobInstance>()),
            rooms.ToDictionary(room => room.Id, _ => new List<ObjectInstance>()),
            new List<ZoneDefinition>());
    }

    public void Dispose()
    {
        _disposables.ForEach(disposable => disposable.Dispose());
        _folders.ForEach(folder => Directory.Delete(folder, recursive: true));
    }

    /// <summary>Scenario 1: granted with setspell and cast by name; the amount is changed in the content alone.</summary>
    [Theory]
    [InlineData("return 7", 57)]
    [InlineData("return 12", 62)]
    public async Task MeadowMend_IsMadeInTheContent_AndHealsWhatItsAmountSays(string amount, int hitPoints)
    {
        var game = Game(Spells(Heal(amount)), admin: true);
        var immortal = Player(game, "Immortal");
        immortal.Context.Player.HitPoints = 50;

        await game.Type(immortal, "setspell 999 80");
        Assert.Equal(["You set your 'meadow mend' spell to 80%."], immortal.Lines());

        await game.Type(immortal, "cast 'meadow mend'");

        Assert.Equal(
            $"You cast meadow mend and heal yourself for {hitPoints - 50} hit points.", immortal.Lines()[0]);
        Assert.Equal(hitPoints, immortal.Context.Player.HitPoints);
        Assert.Equal(immortal.Context.Player.MaxMana - 8, immortal.Context.Player.Mana);
        Assert.Equal(1, immortal.Context.Player.WaitState);
    }

    /// <summary>
    /// An amount written as a number is that number; as text, a formula. Both heal alike, with the same outcome and
    /// messages, up to the maximum and never below what the target has (docs/intents/24-effect-fields.md).
    /// </summary>
    [Theory]
    [InlineData("7")]
    [InlineData("\"return 7\"")]
    public async Task MeadowMend_WithANumberOrAFormula_HealsTheSame(string amount)
    {
        var game = Game(Spells($$"""{"kind": "heal", "amount": {{amount}}}"""));
        var caster = Player(game, "Caster");
        var ally = Player(game, "Ally");
        caster.Context.Player.SetSpell(MeadowMend, 100);
        caster.Context.Player.HitPoints = 50;

        await game.Type(caster, "cast 'meadow mend'");

        Assert.Equal(["You cast meadow mend and heal yourself for 7 hit points."], caster.Lines());
        Assert.Equal(57, caster.Context.Player.HitPoints);

        foreach (var (before, after) in new[] { (98, 100), (110, 110) })
        {
            ally.Context.Player.HitPoints = (short)before;
            caster.Context.Player.WaitState = 0;
            ally.Lines();

            await game.Type(caster, "cast 999 ally");

            Assert.Equal(
                [$"You cast meadow mend on Ally, healing them for {after - before} hit points."], caster.Lines());
            Assert.Equal(
                [Heard("meadow mend"), $"Caster casts meadow mend on you, healing you for {after - before} hit points."],
                ally.Lines());
            Assert.Equal(after, ally.Context.Player.HitPoints);
        }

        caster.Context.Player.HitPoints = 50;
        var spell = game.Service<SpellRegistry>().Find("meadow mend")!;
        var result = game.Service<SpellCasting>().Help(spell, caster.Context.Player, caster.Context.Player);

        Assert.Equal(new Healed(7), Assert.IsType<EffectOutcome<Healed>>(result.Effect).Result);
        Assert.Equal(57, caster.Context.Player.HitPoints);
    }

    /// <summary>
    /// Text is always a formula: "7" is no Lua, and the check names the amount as a broken formula, as it would any
    /// other. Only a JSON number is a number.
    /// </summary>
    [Fact]
    public void AnAmountOfQuotedDigits_IsABrokenFormula()
    {
        var content = Folder(SpellsFile("""{"kind": "heal", "amount": "7"}"""));
        File.Copy(
            Path.Combine(RealWorld.RepositoryRoot, "content", "skills", "skills.json"),
            Path.Combine(Directory.CreateDirectory(Path.Combine(content, "skills")).FullName, "skills.json"));

        var rules = ServerBootstrap.BuildRules(content);
        var errors = ServerBootstrap.CheckFormulas(
            rules.Formulas, rules.SkillRegistry, rules.SpellRegistry,
            RulesContentLoader.Load(Path.Combine(RealWorld.RepositoryRoot, "content")).Rules);

        var error = Assert.Single(errors);
        Assert.StartsWith("Lua syntax error in formula meadow mend.effects[0].amount (\"7\")", error);
    }

    /// <summary>Scenario 2: what the heal restored, not what it asked for, is in the messages.</summary>
    [Fact]
    public async Task MeadowMend_ByNumber_AtAnAlly_SaysWhatItRestored()
    {
        var game = Game(Spells(Heal("return 7")));
        var caster = Player(game, "Caster");
        var ally = Player(game, "Ally");
        var onlooker = Player(game, "Onlooker");
        caster.Context.Player.SetSpell(MeadowMend, 100);
        ally.Context.Player.HitPoints = 98;

        await game.Type(caster, "cast 999 ally");

        Assert.Equal(["You cast meadow mend on Ally, healing them for 2 hit points."], caster.Lines());
        Assert.Equal(
            [Heard("meadow mend"), "Caster casts meadow mend on you, healing you for 2 hit points."], ally.Lines());
        Assert.Equal([Heard("meadow mend"), "Caster casts meadow mend on Ally."], onlooker.Lines());
        Assert.Equal(100, ally.Context.Player.HitPoints);
    }

    /// <summary>
    /// Above the maximum, as after taking off regeneration gear, a heal takes nothing away: the maximum only limits
    /// what it can give.
    /// </summary>
    [Fact]
    public async Task MeadowMend_AtAnAllyAboveTheirMaximum_LeavesThemThere()
    {
        var game = Game(Spells(Heal("return 7")));
        var caster = Player(game, "Caster");
        var ally = Player(game, "Ally");
        caster.Context.Player.SetSpell(MeadowMend, 100);
        ally.Context.Player.HitPoints = 110;

        await game.Type(caster, "cast 999 ally");

        Assert.Equal(["You cast meadow mend on Ally, healing them for 0 hit points."], caster.Lines());
        Assert.Equal(
            [Heard("meadow mend"), "Caster casts meadow mend on you, healing you for 0 hit points."], ally.Lines());
        Assert.Equal(110, ally.Context.Player.HitPoints);

        var spell = game.Service<SpellRegistry>().Find("meadow mend")!;
        var result = game.Service<SpellCasting>().Help(spell, caster.Context.Player, ally.Context.Player);

        Assert.Equal(new Healed(0), Assert.IsType<EffectOutcome<Healed>>(result.Effect).Result);
        Assert.Equal(110, ally.Context.Player.HitPoints);
    }

    /// <summary>The handler knows nothing of Lua, spells or levels: only how much, and whom.</summary>
    [Theory]
    [InlineData(50, 57, 7)]
    [InlineData(98, 100, 2)]
    [InlineData(100, 100, 0)]
    [InlineData(110, 110, 0)]
    public void AHeal_RestoresUpToTheMaximum_AndSaysHowMuch(int before, int after, int restored)
    {
        var target = new PlayerState(1, "Ally", Yard, level: 10, "cleric", "human", sex: 1)
        {
            MaxHitPoints = 100, HitPoints = (short)before
        };

        Assert.Equal(
            new Healed(restored), new HealHandler(new EffectiveStats(RulesContent.Empty)).Apply(new Heal(7), target));
        Assert.Equal(after, target.HitPoints);
    }

    /// <summary>A heal never hurts, and one too big to count stops at the maximum.</summary>
    [Theory]
    [InlineData(-5, 50)]
    [InlineData(int.MaxValue, 100)]
    public void AHeal_BelowNothingOrBeyondCounting_StaysBetweenWhereItWasAndTheMaximum(int amount, int after)
    {
        var target = new PlayerState(1, "Ally", Yard, level: 10, "cleric", "human", sex: 1)
        {
            MaxHitPoints = 100, HitPoints = 50
        };

        new HealHandler(new EffectiveStats(RulesContent.Empty)).Apply(new Heal(amount), target);

        Assert.Equal(after, target.HitPoints);
    }

    /// <summary>Whoever uses the spell supplies the level; casting supplies the caster's.</summary>
    [Theory]
    [InlineData(5)]
    [InlineData(20)]
    public void TheAmount_IsWorkedOutAtTheLevelSupplied(int level)
    {
        var asked = new List<Heal>();
        var formulas = new FormulaEvaluator();
        var catalog = new EffectCatalog(formulas).Add(new HealEffect(), new HealsNobody(asked));
        var spell = new SpellRegistry(
            new SpellMetadataRegistry(Spells(Heal("return level"))), formulas, catalog,
            NullLogger<SpellRegistry>.Instance).Find("meadow mend")!;
        var ally = new PlayerState(1, "Ally", Yard, level: 50, "cleric", "human", sex: 1);

        spell.Effect!.Apply(new EffectUse(spell, ally, ally, level));

        Assert.Equal([new Heal(level)], asked);
    }

    /// <summary>Notes each heal it is asked for, and heals nobody.</summary>
    private sealed class HealsNobody(List<Heal> asked) : IEffectHandler<Heal, Healed>
    {
        public Healed Apply(Heal heal, ICombatant target)
        {
            asked.Add(heal);
            return new Healed(0);
        }
    }

    /// <summary>Scenario 3: a definition the engine can't run in full is kept, reported, and offered to nobody.</summary>
    [Theory]
    [InlineData("""{"kind": "sparkle"}""",
        "effects[0] has unknown kind 'sparkle' (there is: heal, restores hit points, up to the target's maximum; " +
        "apply_affect, gives the target bonuses to stats for a time, renewed by a recast)")]
    [InlineData("""{"kind": "heal", "amount": "return 7"}, {"kind": "sparkle"}""",
        "effects[1] has unknown kind 'sparkle' (there is: heal, restores hit points, up to the target's maximum; " +
        "apply_affect, gives the target bonuses to stats for a time, renewed by a recast); " +
        "a spell has one effect for now, and this one has 2")]
    [InlineData("""{"kind": "heal", "amount": "return 7"}, {"kind": "heal", "amount": "return 7"}""",
        "a spell has one effect for now, and this one has 2")]
    [InlineData("""{"kind": "heal"}""", "effects[0] (heal) has no amount, the hit points to restore")]
    [InlineData("""{"kind": "heal", "amount": null}""", "effects[0] (heal) has no amount, the hit points to restore")]
    [InlineData("""{"kind": "heal", "amount": "return 7", "target": "caster"}""",
        "effects[0] (heal) has 'target', which heal doesn't take")]
    public async Task AnEffectTheEngineCantRun_LeavesTheSpellOut_AndCureLightWorks(string effects, string why)
    {
        var spells = Spells(effects);
        Assert.Equal("meadow mend", spells[999].Name);
        var game = Game(spells, admin: true);
        var caster = Player(game, "Caster");
        caster.Context.Player.SetSpell(MeadowMend, 80);
        caster.Context.Player.SetSpell(new SpellId(16), 100);
        caster.Context.Player.HitPoints = 50;

        foreach (var line in new[] { "setspell 999 50", "setspell 'meadow mend' 50", "setspell meadow 50" })
        {
            await game.Type(caster, line);
            Assert.Equal([$"Unknown spell: {line[9..^3].Trim('\'')}", TheSeven], caster.Lines());
        }

        foreach (var line in new[] { "cast 'meadow mend'", "cast 999", "cast 999 caster" })
        {
            await game.Type(caster, line);
            Assert.Equal([Unknown], caster.Lines());
        }

        Assert.Equal(80, caster.Context.Player.GetSpell(MeadowMend));
        Assert.Empty(caster.Context.Player.GetAllSpellgainTimes());
        Assert.Equal(50, caster.Context.Player.HitPoints);
        Assert.Equal(caster.Context.Player.MaxMana, caster.Context.Player.Mana);
        Assert.Equal(0, caster.Context.Player.WaitState);
        Assert.Equal(
            [$"Spell 999 'meadow mend' can't be cast: {why}. Neither cast nor setspell offers it."],
            game.Log.GetSnapshot().Where(record => record.Level == LogLevel.Warning).Select(record => record.Message));

        await game.Type(caster, "spells");
        Assert.Contains(caster.Lines(), line => line.Contains("meadow mend"));

        await game.Type(caster, "cast 'cure light'");
        Assert.Equal(["You cast cure light and heal yourself for 2 hit points."], caster.Lines());
        Assert.Equal(52, caster.Context.Player.HitPoints);
    }

    /// <summary>"cure" is cure critic, 15: a spell 2 called cure blindness that nobody can cast doesn't count.</summary>
    [Fact]
    public async Task ASpellNobodyCanCast_DoesntHideTheNextOneByItsName()
    {
        var spells = Spells(
            Heal("return 7"),
            """{"id": 2, "name": "cure blindness", "targetType": "SingleAlly", "effects": [{"kind": "unblind"}]}""");
        var game = Game(spells, admin: true);
        var caster = Player(game, "Caster");
        caster.Context.Player.HitPoints = 50;

        await game.Type(caster, "setspell cure 100");
        await game.Type(caster, "cast 'cure'");

        Assert.Equal(
            ["You set your 'cure critic' spell to 100%.", "You cast cure critic and heal yourself for 6 hit points."],
            caster.Lines());
    }

    /// <summary>Scenario 4: knowing a spell outlasts the content not being able to run it, or not having it at all.</summary>
    [Fact]
    public async Task KnowledgeOfMeadowMend_OutlastsItBeingUnsupported_AndGone()
    {
        var character = new Character
        {
            AccountId = 1, Name = "Caster", Race = "Human", CharacterClass = "Cleric", Sex = "Male", Level = 10,
            RoomId = Yard, HitPoints = 50, MaxHitPoints = 100, Mana = 100, MaxMana = 100, Movement = 100,
            MaxMovement = 100, CreatedAt = Time,
            Spells = """{"999":80}""", LastSpellgainTimes = """{"999":"2026-01-23T12:34:56Z"}"""
        };

        foreach (var spells in new[] { Spells("""{"kind": "sparkle"}"""), RealSpells() })
        {
            var player = CharacterMapper.ToPlayerState(character, 1, _world, TestAffects.Definitions, NullLogger.Instance);
            var game = Game(spells);
            var caster = Join(game, player);

            await game.Type(caster, "cast 999");

            Assert.Equal([Unknown], caster.Lines());
            game.Leave(caster);
            CharacterMapper.UpdateCharacterFromPlayerState(character, player);
            Assert.Equal("""{"999":80}""", character.Spells);
            Assert.Equal("""{"999":"2026-01-23T12:34:56Z"}""", character.LastSpellgainTimes);
        }

        var restored = CharacterMapper.ToPlayerState(character, 1, _world, TestAffects.Definitions, NullLogger.Instance);
        Assert.Equal(80, restored.GetSpell(MeadowMend));
        Assert.Equal(Time, restored.GetAllSpellgainTimes()[MeadowMend]);
        var supported = Game(Spells(Heal("return 7")));
        var again = Join(supported, restored);

        await supported.Type(again, "cast 'meadow mend'");

        Assert.Equal("You cast meadow mend and heal yourself for 7 hit points.", again.Lines()[0]);
        Assert.Equal(57, restored.HitPoints);
    }

    /// <summary>
    /// Scenario 5: what startup and --validate check, with a heal whose amount isn't Lua. The cures' amounts are
    /// checked the same way.
    /// </summary>
    [Theory]
    [InlineData(999, "meadow mend")]
    [InlineData(16, "cure light")]
    [InlineData(15, "cure critic")]
    public void ABrokenAmount_StopsTheServer_NamingIt(int id, string name)
    {
        var file = SpellsFile(Heal("return 7"));
        var spell = file["spells"]!.AsArray().Single(spell => (int)spell!["id"]! == id)!;
        spell["effects"]![0]!["amount"] = "return level +";
        var content = Folder(file);
        File.Copy(
            Path.Combine(RealWorld.RepositoryRoot, "content", "skills", "skills.json"),
            Path.Combine(Directory.CreateDirectory(Path.Combine(content, "skills")).FullName, "skills.json"));

        var rules = ServerBootstrap.BuildRules(content);
        var errors = ServerBootstrap.CheckFormulas(
            rules.Formulas, rules.SkillRegistry, rules.SpellRegistry,
            RulesContentLoader.Load(Path.Combine(RealWorld.RepositoryRoot, "content")).Rules);

        var error = Assert.Single(errors);
        Assert.Contains($"{name}.effects[0].amount", error);
        Assert.Contains("syntax error", error);
    }

    /// <summary>
    /// Content written before effects: a healingFormula is a heal of that amount, whatever the spell's target, as the
    /// cure classes were.
    /// </summary>
    [Fact]
    public async Task AHealingFormula_TheOldWay_IsAHealOfThatAmount()
    {
        var file = SpellsFile(Heal("return 7"));
        var spell = file["spells"]!.AsArray().Single(spell => (int)spell!["id"]! == 999)!.AsObject();
        spell.Remove("effects");
        spell["mechanics"] = JsonNode.Parse("""{"healingFormula": "return 7"}""");
        spell["targetType"] = "Self";
        var game = Game(ContentLoader.LoadSpells(Folder(file)).ToDictionary());
        var caster = Player(game, "Caster");
        caster.Context.Player.SetSpell(MeadowMend, 100);
        caster.Context.Player.HitPoints = 50;

        await game.Type(caster, "cast 'meadow mend'");

        Assert.Equal(["You cast meadow mend and heal yourself for 7 hit points."], caster.Lines());
        Assert.Equal("meadow mend.mechanics.healingFormula", Assert.Single(((IFormulaSource)Registry(
            ContentLoader.LoadSpells(Folder(file)).ToDictionary()).Find("999")!).FormulaSlots).Name);
    }

    /// <summary>
    /// Scenario 8, at the content's edge: the loader makes a healingFormula one heal, located at that field. Written
    /// with effects too, both are kept as written, and the definition says it can't be read one way only.
    /// </summary>
    [Fact]
    public void TheLoader_AdaptsAHealingFormula_AndKeepsBothWhenThereAreTwoWays()
    {
        var file = SpellsFile(Heal("return 7"));
        var spells = file["spells"]!.AsArray();
        var old = spells.Single(spell => (int)spell!["id"]! == 999)!.AsObject();
        old.Remove("effects");
        old["mechanics"] = JsonNode.Parse("""{"healingFormula": "return 7"}""");
        var critic = spells.Single(spell => (int)spell!["id"]! == 15)!;
        critic["mechanics"] = JsonNode.Parse("""{"healingFormula": "return 9"}""");

        var loaded = ContentLoader.LoadSpells(Folder(file));

        var adapted = Assert.Single(loaded[999].Effects!);
        Assert.Equal(("heal", "mechanics.healingFormula", true, "return 7"),
            (adapted.Kind, adapted.At, adapted.Adapted, Assert.Single(adapted.Fields, field => field.Key == "amount").Value.GetString()));
        Assert.Empty(loaded[999].ContentProblems);
        var both = loaded[15];
        Assert.Equal("effects[0]", Assert.Single(both.Effects!).At);
        Assert.Equal("return 9", both.Mechanics!.HealingFormula);
        Assert.Equal(
            [
                new ContentProblem("mechanics.healingFormula",
                    "it has effects and a mechanics.healingFormula, the old way to write a heal; keep one")
            ],
            both.ContentProblems);
    }

    /// <summary>
    /// An effect is used on whoever the spell helps: not on an enemy, nor the room. (A target that is none, such as
    /// SingelAlly, the reader refuses first: SpellValidationTests.ATargetTypeThatIsNone_IsAnError_AtIt.)
    /// </summary>
    [Theory]
    [InlineData(false, "SingleEnemy", "effects are for targetType SingleAlly for now, not 'SingleEnemy'")]
    [InlineData(false, "Self", "effects are for targetType SingleAlly for now, not 'Self'")]
    [InlineData(true, "SingleEnemy", "effects are for targetType Self or SingleAlly for now, not 'SingleEnemy'")]
    [InlineData(true, "Room", "effects are for targetType Self or SingleAlly for now, not 'Room'")]
    public void AnEffect_ForATargetItCantBeUsedOn_LeavesTheSpellOut(bool oldWay, string target, string why)
    {
        var file = SpellsFile(Heal("return 7"));
        var spell = file["spells"]!.AsArray().Single(spell => (int)spell!["id"]! == 999)!.AsObject();
        spell["targetType"] = target;
        if (oldWay)
        {
            spell.Remove("effects");
            spell["mechanics"] = JsonNode.Parse("""{"healingFormula": "return 7"}""");
        }

        var formulas = new FormulaEvaluator();
        var log = new FakeLogger<SpellRegistry>();
        var registry = new SpellRegistry(
            new SpellMetadataRegistry(ContentLoader.LoadSpells(Folder(file))), formulas,
            GameEffects.Catalog(formulas, new EffectiveStats(RulesContent.Empty)), log);

        Assert.Null(registry.Find("999"));
        Assert.Equal(
            [$"Spell 999 'meadow mend' can't be cast: {why}. Neither cast nor setspell offers it."],
            log.Collector.GetSnapshot().Select(record => record.Message));
    }

    /// <summary>Two ways to write what a spell does, or effects for a spell that has a class: nothing is guessed.</summary>
    [Theory]
    [InlineData(999, """{"healingFormula": "return 9"}""",
        "Spell 999 'meadow mend' can't be cast: it has effects and a mechanics.healingFormula, the old way to " +
        "write a heal; keep one. Neither cast nor setspell offers it.")]
    [InlineData(32, null,
        "Spell 32 'magic missile' can't be cast: it has effects, and MagicMissileSpell is written for it in code. " +
        "Neither cast nor setspell offers it.")]
    public void EffectsAndAnotherWayToCast_LeaveTheSpellOut(int id, string? mechanics, string warning)
    {
        var file = SpellsFile(Heal("return 7"));
        var spell = file["spells"]!.AsArray().Single(spell => (int)spell!["id"]! == id)!;
        spell["effects"] = JsonNode.Parse($"[{Heal("return 7")}]");
        if (mechanics != null)
        {
            spell["mechanics"] = JsonNode.Parse(mechanics);
        }

        var log = new FakeLogger<SpellRegistry>();
        var formulas = new FormulaEvaluator();
        var registry = new SpellRegistry(
            new SpellMetadataRegistry(ContentLoader.LoadSpells(Folder(file))), formulas,
            GameEffects.Catalog(formulas, new EffectiveStats(RulesContent.Empty)), log);

        Assert.Null(registry.Find(id.ToString()));
        Assert.Equal([warning], log.Collector.GetSnapshot().Select(record => record.Message));
    }

    private static string Heal(string amount) => $$"""{"kind": "heal", "amount": "{{amount}}"}""";

    /// <summary>The content's spells and Meadow Mend: cure light as the content has it, numbered 999.</summary>
    private Dictionary<int, SpellMetadata> Spells(string effects, params string[] more) =>
        ContentLoader.LoadSpells(Folder(SpellsFile(effects, more))).ToDictionary();

    private static JsonObject SpellsFile(string effects, params string[] more)
    {
        var file = JsonNode.Parse(File.ReadAllText(
            Path.Combine(RealWorld.RepositoryRoot, "content", "spells", "spells.json")))!.AsObject();
        var spells = file["spells"]!.AsArray();
        var meadowMend = spells.Single(spell => (int)spell!["id"]! == 16)!.DeepClone();
        meadowMend["id"] = 999;
        meadowMend["name"] = "meadow mend";
        meadowMend["effects"] = JsonNode.Parse($"[{effects}]");
        spells.Add(meadowMend);
        foreach (var spell in more)
        {
            spells.Add(JsonNode.Parse(spell));
        }

        return file;
    }

    private string Folder(JsonObject spellsFile)
    {
        var content = Directory.CreateTempSubdirectory("elitemud-meadow-mend-").FullName;
        _folders.Add(content);
        Directory.CreateDirectory(Path.Combine(content, "spells"));
        File.WriteAllText(Path.Combine(content, "spells", "spells.json"), spellsFile.ToJsonString());
        return content;
    }

    private static Dictionary<int, SpellMetadata> RealSpells() =>
        ContentLoader.LoadSpells(Path.Combine(RealWorld.RepositoryRoot, "content")).ToDictionary();

    private static SpellRegistry Registry(Dictionary<int, SpellMetadata> spells)
    {
        var formulas = new FormulaEvaluator();
        return new SpellRegistry(
            new SpellMetadataRegistry(spells), formulas,
            GameEffects.Catalog(formulas, new EffectiveStats(RulesContent.Empty)), NullLogger<SpellRegistry>.Instance);
    }

    private TestGame Game(Dictionary<int, SpellMetadata> spells, bool admin = false)
    {
        var game = new TestGame(_world, new FixedRandom(1), spells: spells, admin: admin);
        _disposables.Insert(0, game);
        return game;
    }

    private static string Heard(string spell) => $"Caster mumbles the formula, '{spell}'";

    private TestConnection Player(TestGame game, string name) =>
        Join(game, new PlayerState(++_ids, name, Yard, level: 10, "magic-user", "human", sex: 1)
        {
            MaxHitPoints = 100, HitPoints = 100
        });

    private TestConnection Join(TestGame game, PlayerState player)
    {
        var connection = game.Connect(player);
        _disposables.Insert(0, connection);
        return connection;
    }
}

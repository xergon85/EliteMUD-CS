using System.Text.Json.Nodes;
using EliteMud.Application;
using EliteMud.Application.Effects;
using EliteMud.Application.Formulas;
using EliteMud.Application.Spells;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Server;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;
using Microsoft.Extensions.Logging.Testing;

namespace EliteMud.Tests.Effects;

/// <summary>
/// An effect's fields as its kind declares them, once: numbers written as numbers or formulas, text, stats, objects and
/// lists, read from the content with their JSON types, bound when the spells load, and worked out at each use
/// (docs/intents/24-effect-fields.md). The kind is <see cref="FieldsEffect"/>, which only the tests have; spell 997,
/// test ward, is made of it.
/// </summary>
public sealed class EffectFieldsTests : IDisposable
{
    private const int Yard = 1;

    private const string Ward = """
        {
          "kind": "test-fields",
          "duration": "return 4 + div(level, 2)",
          "modifiers": [
            { "stat": "hitroll", "modifier": 2 },
            { "stat": "saving_magic", "modifier": "return 1 + div(level, 10)" }
          ],
          "messages": { "recipient": "You feel {ready^steady}." }
        }
        """;

    private const string Modifier = "test ward.effects[0].modifiers[1].modifier";

    private readonly List<string> _folders = [];
    private readonly FieldsHandler _handler = new();
    private readonly PlayerState _target = new(1, "Ally", Yard, level: 10, "cleric", "human", sex: 1)
    {
        MaxHitPoints = 100, HitPoints = 10
    };

    public void Dispose() => _folders.ForEach(folder => Directory.Delete(folder, recursive: true));

    /// <summary>Scenario 2: one binding, used at two levels, gives each field its typed value.</summary>
    [Fact]
    public void OneBinding_GivesEveryFieldItsValue_AtEachLevel()
    {
        var definition = ContentLoader.LoadSpells(Folder(Ward))[997];
        Assert.Empty(Catalog().Bind(Assert.Single(definition.Effects!),
            new EffectOwner(AffectSource.Spell(new SpellId(997)), definition.Name)).Problems);
        var spell = Registry(Ward).Find("test ward")!;

        var high = Use(spell, level: 20);
        var low = Use(spell, level: 10);

        Assert.Equal(14, high.Duration);
        Assert.Equal([new StatModifier<Hitroll>(2), new StatModifier<SavingMagic>(3)], high.Modifiers);
        Assert.Equal(9, low.Duration);
        Assert.Equal([new StatModifier<Hitroll>(2), new StatModifier<SavingMagic>(2)], low.Modifiers);
        Assert.Equal(new FieldMessages("You feel {ready^steady}.", ""), high.Messages);
        Assert.Equal(high.Messages, low.Messages);
        Assert.Equal([high, low], _handler.Asked);
    }

    /// <summary>A field the content may leave out has its default, whole or inside an object.</summary>
    [Fact]
    public void AFieldLeftOut_HasItsDefault()
    {
        var without = WardWith(effect => effect.Remove("messages"));
        var withRoom = WardWith(effect => effect["messages"]!["room"] = "$n looks {ready^steady}.");

        Assert.Equal(new FieldMessages("You feel different.", ""), Use(Registry(without).Find("test ward")!).Messages);
        Assert.Equal(
            new FieldMessages("You feel {ready^steady}.", "$n looks {ready^steady}."),
            Use(Registry(withRoom).Find("test ward")!).Messages);
    }

    /// <summary>
    /// A name written twice in one object is a problem at that object, at any depth: JSON readers disagree on which copy
    /// counts, so the game takes neither, and the spell is left out.
    /// </summary>
    [Theory]
    [InlineData("""{"kind": "test-fields", "duration": 4, "modifiers": [{"stat": "hitroll", "modifier": "return random(1,6)", "modifier": 2}]}""",
        "effects[0].modifiers[0] (test-fields) has modifier twice")]
    [InlineData("""{"kind": "test-fields", "duration": "return level +", "duration": 4, "modifiers": []}""",
        "effects[0] (test-fields) has duration twice")]
    [InlineData("""{"kind": "heal", "amount": "return random(", "amount": 7}""",
        "effects[0] (heal) has amount twice")]
    public void ANameWrittenTwice_LeavesTheSpellOut(string effect, string why)
    {
        var log = new FakeLogger<SpellRegistry>();
        var formulas = new FormulaEvaluator();
        var registry = new SpellRegistry(
            new SpellMetadataRegistry(ContentLoader.LoadSpells(Written(effect))), formulas, Catalog(formulas), log);

        Assert.Null(registry.Find("test ward"));
        Assert.Equal(
            [$"Spell 997 'test ward' can't be cast: {why}. Neither cast nor setspell offers it."],
            log.Collector.GetSnapshot().Select(record => record.Message));
        Assert.Empty(FormulaChecker.Check(formulas, registry.GetAllSpells().OfType<IFormulaSource>()
            .SelectMany(spell => spell.FormulaSlots)));
    }

    /// <summary>
    /// A default is JSON, read when the kind is added to a catalog as content would be, nested defaults and formulas
    /// included: one the content couldn't have stops the registration, even if every spell writes the field.
    /// </summary>
    public static TheoryData<string, EffectField, string> BadDefaults => new()
    {
        { "read-only stat", new StatField("stat", "the stat it changes").Or("to_hit"),
            "stat (test-defaults) is 'to_hit', a stat nothing can change" },
        { "unknown stat", new StatField("stat", "the stat it changes").Or("hitrol"),
            "stat (test-defaults) is 'hitrol', which is no stat" },
        { "number for text", new TextField("note", "what it notes").Or(5),
            "note (test-defaults) is 5; it takes text" },
        { "random", Steady().Or("return random(1, 6)"),
            "formula test-defaults default.modifier (\"return random(1, 6)\") uses random, which it can't: it must " +
            "come out the same every time" },
        { "fraction", Steady().Or(2.5), "modifier (test-defaults) is 2.5, which isn't a whole number" },
        { "blank formula", Steady().Or(" "),
            "modifier (test-defaults) is blank; it takes a whole number, or a formula of level without random" },
        { "object", Note(new TextField("room", "what the room is told").Or("")).Or(new JsonObject { ["recipient"] = 5 }),
            "messages.recipient (test-defaults) is 5; it takes text" },
        { "object's part", Note(new TextField("room", "what the room is told").Or(true)),
            "messages.room (test-defaults) is true; it takes text" },
        { "list", Bonuses(Steady()).Or(new JsonArray(new JsonObject { ["stat"] = "to_hit", ["modifier"] = 1 })),
            "modifiers[0].stat (test-defaults) is 'to_hit', a stat nothing can change" },
        { "list entry's part", Bonuses(Steady().Or("return random(1, 6)")),
            "formula test-defaults default.modifiers[].modifier (\"return random(1, 6)\") uses random, which it " +
            "can't: it must come out the same every time" }
    };

    [Theory]
    [MemberData(nameof(BadDefaults))]
    public void ADefaultContentCouldntHave_StopsTheKindsRegistration(string what, EffectField field, string why)
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => new EffectCatalog(new FormulaEvaluator()).Add(new DefaultsEffect(field), new DefaultsHandler()));

        Assert.Equal($"Effect kind 'test-defaults' has a default content couldn't have: {why}", error.Message);
        Assert.NotEmpty(what);
    }

    /// <summary>The kind is refused when the game starts, though every spell writes the field.</summary>
    [Fact]
    public void ABadDefault_StopsTheGame_ThoughEverySpellWritesTheField()
    {
        var spells = ContentLoader.LoadSpells(Folder("""{"kind": "test-defaults", "stat": "hitroll"}""")).ToDictionary();

        Assert.Throws<InvalidOperationException>(() => new TestGame(
            TestWorld(), new FixedRandom(1), spells: spells,
            effects: catalog => catalog.Add(
                new DefaultsEffect(new StatField("stat", "the stat it changes").Or("to_hit")), new DefaultsHandler())));
    }

    [Fact]
    public void ADefault_CantBeNothing() =>
        Assert.Equal("value", Assert.Throws<ArgumentNullException>(
            () => new TextField("note", "what it notes").Or((string)null!)).ParamName);

    /// <summary>A good default is what a field left out comes to, typed as the content's own value would be.</summary>
    [Fact]
    public void AGoodDefault_IsUsed_WhenTheContentLeavesTheFieldOut()
    {
        var stat = new StatField("stat", "the stat it changes").Or("hitroll");
        var steady = Steady().Or(5);
        var level = new NumberField<LevelInputs>("level", "a level", Randomness.Allowed).Or("return level");

        var left = Use<Defaulted>(Defaults("""{"kind": "test-defaults"}""", stat, steady, level), level: 20).Fields;
        var written = Use<Defaulted>(Defaults(
            """{"kind": "test-defaults", "stat": "damroll", "modifier": 3, "level": 7}""", stat, steady, level)).Fields;

        Assert.Equal(new StatModifier<Hitroll>(2), left.Get(stat).Modifier(2));
        Assert.Equal((5, 20), (left.Get(steady).At(new LevelInputs(20)), left.Get(level).At(new LevelInputs(20))));
        Assert.Equal(new StatModifier<Damroll>(2), written.Get(stat).Modifier(2));
        Assert.Equal((3, 7), (written.Get(steady).At(new LevelInputs(20)), written.Get(level).At(new LevelInputs(20))));
    }

    /// <summary>
    /// What the catalog checked is what binds: a kind's fields are taken once, when it is added, so changing the array
    /// they came from afterwards changes nothing.
    /// </summary>
    [Fact]
    public void ChangingAKindsFieldsAfterItsAdded_ChangesNothing()
    {
        var steady = Steady().Or(5);
        var fields = new EffectField[] { steady };
        var formulas = new FormulaEvaluator();
        var catalog = new EffectCatalog(formulas).Add(new DefaultsEffect(fields), new DefaultsHandler());

        fields[0] = new TextField("other", "something else").Or(true);

        var left = Registry(Spell("""{"kind": "test-defaults"}"""), catalog: catalog, formulas: formulas).Find("test ward")!;
        var written = Registry(Spell("""{"kind": "test-defaults", "modifier": 3}"""), catalog: catalog, formulas: formulas)
            .Find("test ward")!;
        var log = new FakeLogger<SpellRegistry>();
        Registry(Spell("""{"kind": "test-defaults", "other": 1}"""), log, catalog, formulas);

        Assert.Equal(5, Use<Defaulted>(left).Fields.Get(steady).At(new LevelInputs(10)));
        Assert.Equal(3, Use<Defaulted>(written).Fields.Get(steady).At(new LevelInputs(10)));
        Assert.Equal(
            "Spell 997 'test ward' can't be cast: effects[0] (test-defaults) has 'other', which test-defaults doesn't " +
            "take. Neither cast nor setspell offers it.",
            Assert.Single(log.Collector.GetSnapshot(), record => record.Message.Contains("test ward")).Message);
    }

    /// <summary>An object takes its parts once, when it is made, so changing the array they came from changes nothing.</summary>
    [Fact]
    public void ChangingAnObjectsPartsAfterItsMade_ChangesNothing()
    {
        var recipient = new TextField("recipient", "what the recipient is told");
        var parts = new EffectField[] { recipient, new TextField("room", "what the room is told").Or("") };
        var messages = new ObjectField<string>("messages", "what it says", read => read.Get(recipient), parts);

        parts[0] = new TextField("other", "something else").Or(true);
        var spell = Defaults("""{"kind": "test-defaults", "messages": {"recipient": "Hi."}}""", messages);

        Assert.Equal(["recipient", "room"], messages.Parts.Select(part => part.Name));
        Assert.Equal("Hi.", Use<Defaulted>(spell).Fields.Get(messages));
    }

    /// <summary>A kind whose fields come out different at each read is read once, and binds as it was checked.</summary>
    [Fact]
    public void AKindsFields_AreReadOnce_WhenItsAdded()
    {
        var kind = new ShiftingEffect();
        var formulas = new FormulaEvaluator();
        var catalog = new EffectCatalog(formulas).Add(kind, new DefaultsHandler());

        var spell = Registry(Spell("""{"kind": "test-shifting"}"""), catalog: catalog, formulas: formulas)
            .Find("test ward")!;

        Assert.Equal(5, Use<Defaulted>(spell).Fields.Get(ShiftingEffect.First).At(new LevelInputs(10)));
        Assert.Equal(1, kind.Reads);
    }

    /// <summary>A kind written twice is no kind at all, whichever copy comes first, a null one included.</summary>
    [Theory]
    [InlineData("""{"kind": "sparkle", "kind": "heal", "amount": 7}""")]
    [InlineData("""{"kind": "heal", "kind": "sparkle", "amount": 7}""")]
    [InlineData("""{"kind": null, "kind": "heal", "amount": 7}""")]
    [InlineData("""{"kind": "heal", "kind": null, "amount": 7}""")]
    public void AKindWrittenTwice_LeavesTheSpellOut(string effect)
    {
        var log = new FakeLogger<SpellRegistry>();
        var formulas = new FormulaEvaluator();
        var registry = new SpellRegistry(
            new SpellMetadataRegistry(ContentLoader.LoadSpells(Written(effect))), formulas, Catalog(formulas), log);

        Assert.Null(registry.Find("test ward"));
        Assert.Equal(
            ["Spell 997 'test ward' can't be cast: effects[0] has kind twice. Neither cast nor setspell offers it."],
            log.Collector.GetSnapshot().Select(record => record.Message));
    }

    /// <summary>
    /// A kind reads only the fields it declared: .Or() returns a new field, and reading the one it was made from is a
    /// mistake in the kind, told as such, not a value of nothing.
    /// </summary>
    [Fact]
    public void ReadingAFieldThatIsntDeclared_Throws_NamingIt()
    {
        var formulas = new FormulaEvaluator();
        var spell = Registry(
            Spell("""{"kind": "test-misread"}"""),
            catalog: new EffectCatalog(formulas).Add(new MisreadEffect(), new MisreadHandler()), formulas: formulas)
            .Find("test ward")!;

        var error = Assert.Throws<InvalidOperationException>(
            () => spell.Effect!.Apply(new EffectUse(spell, _target, _target, 10)));

        Assert.Equal(
            "Field 'note' (what it notes) isn't one of the effect's declared fields. .Or() returns a new field: " +
            "read the one .Or() returned.",
            error.Message);
    }

    /// <summary>Startup and --validate leave a heal with its amount written twice out too, and check no formula of it.</summary>
    [Fact]
    public void AHealWithItsAmountTwice_IsLeftOut_AtStartupAndValidation()
    {
        var content = Written("""{"kind": "heal", "amount": "return random(", "amount": 7}""");
        File.Copy(
            Path.Combine(RealWorld.RepositoryRoot, "content", "skills", "skills.json"),
            Path.Combine(Directory.CreateDirectory(Path.Combine(content, "skills")).FullName, "skills.json"));

        var rules = ServerBootstrap.BuildRules(content);

        Assert.Null(rules.SpellRegistry.Find("test ward"));
        Assert.NotNull(rules.SpellRegistry.Find("cure light"));
        Assert.Empty(ServerBootstrap.CheckFormulas(
            rules.Formulas, rules.SkillRegistry, rules.SpellRegistry,
            RulesContentLoader.Load(Path.Combine(RealWorld.RepositoryRoot, "content")).Rules));
    }

    /// <summary>A null field counts as not written, inside an object as at the top.</summary>
    [Fact]
    public void ANullField_IsNotWritten_AtAnyDepth()
    {
        var spell = Registry(WardWith(effect =>
        {
            effect["modifiers"]![0]!["unused"] = null;
            effect["messages"]!["room"] = null;
        })).Find("test ward")!;

        Assert.Equal(new FieldMessages("You feel {ready^steady}.", ""), Use(spell).Messages);
    }

    /// <summary>What a builder is told about the kind comes from its one declaration.</summary>
    [Fact]
    public void TheDeclaration_TellsBuildersEveryField()
    {
        Assert.Equal(
            [
                "duration: game hours it lasts (required; a whole number, or a formula of level)",
                "modifiers: the stats it changes (required; a list)",
                "modifiers[]: a stat and how much it changes (required; an object with stat and modifier)",
                "modifiers[].stat: the stat it changes (required; the name of a stat effects can change)",
                "modifiers[].modifier: how much it changes the stat, the same at every use (required; a whole number, " +
                "or a formula of level without random)",
                "messages: what it says (optional; an object with recipient and room)",
                "messages.recipient: what the recipient is told (required; text)",
                "messages.room: what the room is told (optional; text)"
            ],
            new FieldsEffect().Fields.SelectMany(field => Describe(field, field.Name)));
    }

    /// <summary>The game has no test-fields: neither its catalog nor its content.</summary>
    [Fact]
    public void TheGame_HasNoTestKind()
    {
        var game = GameEffects.Catalog(new FormulaEvaluator(), new EffectiveStats(RulesContent.Empty));
        var effect = Assert.Single(ContentLoader.LoadSpells(Folder(Ward))[997].Effects!);

        Assert.StartsWith("effects[0] has unknown kind 'test-fields'", Assert.Single(game.Bind(effect, new EffectOwner(AffectSource.Spell(new SpellId(997)), "test ward")).Problems).Message);
        Assert.DoesNotContain("test-", File.ReadAllText(
            Path.Combine(RealWorld.RepositoryRoot, "content", "spells", "spells.json")));
    }

    /// <summary>The test catalog's kind is cast like any other: its one line is all the registration it needs.</summary>
    [Fact]
    public async Task TheTestKind_IsCastThroughTheGame()
    {
        using var game = new TestGame(
            TestWorld(), new FixedRandom(1), spells: ContentLoader.LoadSpells(Folder(Ward)).ToDictionary(),
            effects: catalog => catalog.Add(new FieldsEffect(), _handler));
        using var caster = game.Connect(new PlayerState(2, "Caster", Yard, level: 20, "cleric", "human", sex: 1));
        caster.Context.Player.SetSpell(new SpellId(997), 100);

        await game.Type(caster, "cast 'test ward'");

        var asked = Assert.Single(_handler.Asked);
        Assert.Equal(14, asked.Duration);
        var spell = game.Service<SpellRegistry>().Find("test ward")!;
        var result = game.Service<SpellCasting>().Help(spell, caster.Context.Player, caster.Context.Player);
        Assert.Equal(14, Assert.IsType<EffectOutcome<Fielded>>(result.Effect).Result.Duration);
    }

    /// <summary>
    /// Scenario 3: a value of the wrong shape is reported at its own path, and the spell is left out whole: its valid
    /// fields and siblings are never used, and the other spells still bind.
    /// </summary>
    [Theory]
    [InlineData("""{"stat": "hitroll", "modifier": 2}""",
        "effects[0].modifiers (test-fields) is an object; it takes a list")]
    [InlineData("""[{"stat": "hitroll", "modifier": 2}, null]""",
        "effects[0].modifiers[1] (test-fields) is null; it takes an object with stat and modifier")]
    [InlineData("""[{"stat": "hitroll", "modifier": 2}, "{\"stat\": \"damroll\", \"modifier\": 1}"]""",
        "effects[0].modifiers[1] (test-fields) is text; it takes an object with stat and modifier")]
    [InlineData("""
        "[{\"stat\": \"hitroll\", \"modifier\": 2}]"
        """,
        "effects[0].modifiers (test-fields) is text; it takes a list")]
    [InlineData("""[{"stat": "hitroll", "modifier": 2}, {"stat": "damroll"}]""",
        "effects[0].modifiers[1] (test-fields) has no modifier, the how much it changes the stat, the same at every use")]
    [InlineData("""[{"stat": "hitroll", "modifier": 2}, {"stat": "damroll", "modifier": null}]""",
        "effects[0].modifiers[1] (test-fields) has no modifier, the how much it changes the stat, the same at every use")]
    [InlineData("""[{"stat": "hitroll", "modifier": 2}, {"stat": "damroll", "modifier": 1, "amount": 1}]""",
        "effects[0].modifiers[1] (test-fields) has 'amount', which test-fields doesn't take")]
    [InlineData("""[{"stat": "hitroll", "modifier": 2}, {"stat": "damroll", "modifier": true}]""",
        "effects[0].modifiers[1].modifier (test-fields) is true; it takes a whole number, or a formula of level without random")]
    [InlineData("""[{"stat": "hitroll", "modifier": 2}, {"stat": "damroll", "modifier": 2.5}]""",
        "effects[0].modifiers[1].modifier (test-fields) is 2.5, which isn't a whole number")]
    [InlineData("""[{"stat": "hitroll", "modifier": 2}, {"stat": "damroll", "modifier": 7.0}]""",
        "effects[0].modifiers[1].modifier (test-fields) is 7.0, which isn't a whole number")]
    [InlineData("""[{"stat": "hitroll", "modifier": 2}, {"stat": "damroll", "modifier": 3000000000}]""",
        "effects[0].modifiers[1].modifier (test-fields) is 3000000000, beyond the whole numbers the game can count")]
    [InlineData("""[{"stat": "hitroll", "modifier": 2}, {"stat": 5, "modifier": 1}]""",
        "effects[0].modifiers[1].stat (test-fields) is 5; it takes the name of a stat effects can change")]
    public void AValueOfTheWrongShape_LeavesTheSpellOut_NamingItsPath(string modifiers, string why)
    {
        var log = new FakeLogger<SpellRegistry>();
        var registry = Registry(WardWith(effect => effect["modifiers"] = JsonNode.Parse(modifiers)), log);

        Assert.Null(registry.Find("test ward"));
        Assert.NotNull(registry.Find("cure light"));
        Assert.Equal(
            [$"Spell 997 'test ward' can't be cast: {why}. Neither cast nor setspell offers it."],
            log.Collector.GetSnapshot().Select(record => record.Message));
        Assert.Empty(_handler.Asked);
    }

    [Theory]
    [InlineData("""{"recipient": 5}""", "effects[0].messages.recipient (test-fields) is 5; it takes text")]
    [InlineData("""{"recipient": "Hi.", "room": false}""", "effects[0].messages.room (test-fields) is false; it takes text")]
    [InlineData("""{}""", "effects[0].messages (test-fields) has no recipient, the what the recipient is told")]
    [InlineData("""["You feel ready."]""",
        "effects[0].messages (test-fields) is a list; it takes an object with recipient and room")]
    [InlineData("""
        "{\"recipient\": \"You feel ready.\"}"
        """,
        "effects[0].messages (test-fields) is text; it takes an object with recipient and room")]
    public void AMessageOfTheWrongShape_LeavesTheSpellOut_NamingItsPath(string messages, string why)
    {
        var log = new FakeLogger<SpellRegistry>();
        var registry = Registry(WardWith(effect => effect["messages"] = JsonNode.Parse(messages)), log);

        Assert.Null(registry.Find("test ward"));
        Assert.Equal(
            [$"Spell 997 'test ward' can't be cast: {why}. Neither cast nor setspell offers it."],
            log.Collector.GetSnapshot().Select(record => record.Message));
    }

    /// <summary>Every problem of one effect is told at once, each at its path.</summary>
    [Fact]
    public void EveryProblem_IsToldAtOnce()
    {
        var log = new FakeLogger<SpellRegistry>();
        Registry(WardWith(effect =>
        {
            effect["duration"] = 1.5;
            effect["modifiers"]![0]!["stat"] = "hitrol";
            effect["colour"] = "blue";
        }), log);

        Assert.Equal(
            "Spell 997 'test ward' can't be cast: effects[0] (test-fields) has 'colour', which test-fields doesn't " +
            "take; effects[0].duration (test-fields) is 1.5, which isn't a whole number; effects[0].modifiers[0].stat " +
            "(test-fields) is 'hitrol', which is no stat. Neither cast nor setspell offers it.",
            Assert.Single(log.Collector.GetSnapshot()).Message);
    }

    /// <summary>
    /// Startup and --validate load the spells the same way (ServerBootstrap.BuildRules): a heal whose amount is of the
    /// wrong shape is left out there too, naming its path, and its formula isn't checked; the other spells are.
    /// </summary>
    [Theory]
    [InlineData("true")]
    [InlineData("2.5")]
    [InlineData("""{"formula": "return 7"}""")]
    public void AHealOfTheWrongShape_IsLeftOut_AtStartupAndValidation(string amount)
    {
        var content = Folder(Spell($$"""{"kind": "heal", "amount": {{amount}}}"""));
        File.Copy(
            Path.Combine(RealWorld.RepositoryRoot, "content", "skills", "skills.json"),
            Path.Combine(Directory.CreateDirectory(Path.Combine(content, "skills")).FullName, "skills.json"));

        var rules = ServerBootstrap.BuildRules(content);

        Assert.Null(rules.SpellRegistry.Find("test ward"));
        Assert.NotNull(rules.SpellRegistry.Find("cure light"));
        Assert.Empty(ServerBootstrap.CheckFormulas(
            rules.Formulas, rules.SkillRegistry, rules.SpellRegistry,
            RulesContentLoader.Load(Path.Combine(RealWorld.RepositoryRoot, "content")).Rules));
    }

    /// <summary>Scenario 4: a stat is bound by the catalog, which says why it can't be one.</summary>
    [Theory]
    [InlineData("hitrol", "effects[0].modifiers[0].stat (test-fields) is 'hitrol', which is no stat")]
    [InlineData("to_hit", "effects[0].modifiers[0].stat (test-fields) is 'to_hit', a stat nothing can change")]
    public void AStatThatCantBeChanged_LeavesTheSpellOut_SayingWhy(string stat, string why)
    {
        var log = new FakeLogger<SpellRegistry>();
        var registry = Registry(WardWith(effect => effect["modifiers"]![0]!["stat"] = stat), log);

        Assert.Null(registry.Find("test ward"));
        Assert.Equal(
            [$"Spell 997 'test ward' can't be cast: {why}. Neither cast nor setspell offers it."],
            log.Collector.GetSnapshot().Select(record => record.Message));
    }

    [Fact]
    public void ANegativeBonus_IsABonusToo()
    {
        var spell = Registry(WardWith(effect => effect["modifiers"]![0] =
            JsonNode.Parse("""{"stat": "armor_class", "modifier": -10}"""))).Find("test ward")!;

        Assert.Equal(new StatModifier<ArmorClass>(-10), Use(spell).Modifiers[0]);
    }

    /// <summary>A stat the game doesn't have is bound once a catalog lists it, with no parser or key table changed.</summary>
    [Fact]
    public void AStatACatalogAdds_IsBound_WithNothingElseChanged()
    {
        var luck = WardWith(effect => effect["modifiers"]![1] =
            JsonNode.Parse("""{"stat": "luck", "modifier": "return div(level, 5)"}"""));
        var formulas = new FormulaEvaluator();
        var catalog = new EffectCatalog(formulas, [.. StatCatalog.All, new ModifiableStatInfo<Luck>(Luck.Key)])
            .Add(new FieldsEffect(), _handler);

        var spell = Registry(luck, catalog: catalog).Find("test ward")!;

        Assert.Equal(new StatModifier<Luck>(4), Use(spell, level: 20).Modifiers[1]);
        Assert.Null(Registry(luck).Find("test ward"));
    }

    /// <summary>
    /// Scenario 5: a modifier must come out the same at every use, so the check refuses random, also when it is
    /// reached another way, and names the field.
    /// </summary>
    [Theory]
    [InlineData("if level > 10 then return random(1, 6) end return 2", "uses random, which it can't")]
    [InlineData("local m = math; return m.random(1, 6)", "uses random, which it can't")]
    [InlineData("return _G.math.random(1, 6)", "uses random, which it can't")]
    [InlineData("if level > 10 then return math[\"random\"](1, 6) end return 2", "uses random, which it can't")]
    [InlineData("if level > 10 then math.randomseed(1) end return 2", "uses random, which it can't")]
    [InlineData("local note = \"--\"; if level > 10 then return random(1, 6) end return 2", "uses random, which it can't")]
    [InlineData("local note = '--'; if level > 10 then return random(1, 6) end return 2", "uses random, which it can't")]
    [InlineData("local n = [[--]]; if level > 10 then return random(1, 6) end return 2", "uses random, which it can't")]
    [InlineData("local n = \"--\"; return victimAC", "unknown variable(s) 'victimAC'")]
    [InlineData("return math[\"ran\" .. \"dom\"](1, 6)", "random isn't allowed here")]
    [InlineData("return level +", "syntax error")]
    [InlineData("return victimAC", "unknown variable(s) 'victimAC'")]
    [InlineData("return level > 10", "returned Boolean but expected a number")]
    public void ABrokenModifierFormula_IsNamedByItsPath(string formula, string why)
    {
        var spell = Registry(WardWith(effect => effect["modifiers"]![1]!["modifier"] = formula)).Find("test ward")!;

        var error = Assert.Single(FormulaChecker.Check(new FormulaEvaluator(), Slots(spell)));

        Assert.Contains($"formula {Modifier} (", error);
        Assert.Contains(why, error);
    }

    [Theory]
    [InlineData("return 1 + div(level, 10)", 3)]
    [InlineData("return math.max(1, div(level, 4))", 5)]
    [InlineData("local bonus = 2; if level > 10 then bonus = 3 end return bonus", 3)]
    [InlineData("return 2 -- random(1, 6)", 2)]
    [InlineData("return #\"random\"", 6)]
    public void ADeterministicModifierFormula_PassesTheCheck_AndWorks(string formula, int atLevel20)
    {
        var spell = Registry(WardWith(effect => effect["modifiers"]![1]!["modifier"] = formula)).Find("test ward")!;

        Assert.Empty(FormulaChecker.Check(new FormulaEvaluator(), Slots(spell)));
        Assert.Equal(new StatModifier<SavingMagic>(atLevel20), Use(spell, level: 20).Modifiers[1]);
    }

    /// <summary>
    /// Random reached in a way the check can't see, or in content nobody checked, fails when the formula runs, before
    /// the handler is asked for anything.
    /// </summary>
    [Theory]
    [InlineData("if level > 10 then return math[\"ran\" .. \"dom\"](1, 6) end return 2")]
    [InlineData("if level > 10 then return random(1, 6) end return 2")]
    [InlineData("local helper = \"random\"; if level > 10 then return math[helper](1, 6) end return 2")]
    public void RandomInAModifier_FailsWhenItRuns_BeforeTheHandler(string formula)
    {
        var spell = Registry(WardWith(effect => effect["modifiers"]![1]!["modifier"] = formula)).Find("test ward")!;

        Assert.Equal(2, Use(spell, level: 5).Modifiers[1] is StatModifier<SavingMagic> low ? low.Amount : 0);
        var error = Assert.Throws<FormulaEvaluationException>(() => Use(spell, level: 20));

        Assert.Contains($"formula {Modifier} (", error.Message);
        Assert.Contains("random isn't allowed here", error.Message);
        Assert.Single(_handler.Asked);
    }

    /// <summary>
    /// Scenario 6: a field that may roll rolls once at each use, and the check's sample run is no part of what is bound.
    /// </summary>
    [Fact]
    public void ARandomDuration_RollsAtEachUse()
    {
        var rolls = new Rolls(5, 30, 70);
        var formulas = new FormulaEvaluator(rolls);
        var spell = Registry(
            WardWith(effect => effect["duration"] = "return random(1, 100)"),
            catalog: new EffectCatalog(formulas).Add(new FieldsEffect(), _handler), formulas: formulas).Find("test ward")!;

        Assert.Empty(FormulaChecker.Check(formulas, Slots(spell)));
        Assert.Equal([30, 70], new[] { Use(spell).Duration, Use(spell).Duration });
        Assert.Equal(3, rolls.Count);
    }

    [Fact]
    public void ARandomHeal_RollsAtEachUse()
    {
        var formulas = new FormulaEvaluator(new Rolls(1, 3, 6));
        var spell = Registry(
            Spell("""{"kind": "heal", "amount": "return random(1, 8)"}"""),
            catalog: GameEffects.Catalog(formulas, new EffectiveStats(RulesContent.Empty)), formulas: formulas)
            .Find("test ward")!;

        Assert.Empty(FormulaChecker.Check(formulas, Slots(spell)));
        var healed = new[] { Use<Healed>(spell), Use<Healed>(spell) };

        Assert.Equal([new Healed(3), new Healed(6)], healed);
        Assert.Equal(19, _target.HitPoints);
    }

    /// <summary>A spell is still one effect, at an ally.</summary>
    [Theory]
    [InlineData("SingleAlly", 2, "a spell has one effect for now, and this one has 2")]
    [InlineData("SingleEnemy", 1, "effects are for targetType SingleAlly for now, not 'SingleEnemy'")]
    public void TheTestKind_KeepsTheSpellsRules(string target, int effects, string why)
    {
        var file = Spell(string.Join(", ", Enumerable.Repeat(Ward, effects)));
        file["spells"]!.AsArray().Single(spell => (int)spell!["id"]! == 997)!["targetType"] = target;
        var log = new FakeLogger<SpellRegistry>();

        Assert.Null(Registry(file, log).Find("test ward"));
        Assert.Equal(
            [$"Spell 997 'test ward' can't be cast: {why}. Neither cast nor setspell offers it."],
            log.Collector.GetSnapshot().Select(record => record.Message));
    }

    private Fielded Use(ISpellHandler spell, int level = 10) => Use<Fielded>(spell, level);

    /// <summary>Test ward made of test-defaults with these fields, written as given.</summary>
    private ISpellHandler Defaults(string effect, params EffectField[] fields)
    {
        var formulas = new FormulaEvaluator();
        return Registry(
            Spell(effect), catalog: new EffectCatalog(formulas).Add(new DefaultsEffect(fields), new DefaultsHandler()),
            formulas: formulas).Find("test ward")!;
    }

    private static NumberField<LevelInputs> Steady() =>
        new("modifier", "how much it changes the stat, the same at every use", Randomness.Forbidden);

    private static ObjectField<string> Note(EffectField room)
    {
        var recipient = new TextField("recipient", "what the recipient is told");
        return new ObjectField<string>("messages", "what it says", messages => messages.Get(recipient), recipient, room);
    }

    private static ListField<int> Bonuses(EffectField amount) => new("modifiers", "the stats it changes",
        new ObjectField<int>("bonus", "a stat and how much it changes", _ => 0,
            new StatField("stat", "the stat it changes"), amount));

    private TResult Use<TResult>(ISpellHandler spell, int level = 10) =>
        Assert.IsType<EffectOutcome<TResult>>(spell.Effect!.Apply(new EffectUse(spell, _target, _target, level))).Result;

    private static IEnumerable<FormulaSlot> Slots(ISpellHandler spell) => ((IFormulaSource)spell).FormulaSlots;

    private EffectCatalog Catalog(FormulaEvaluator? formulas = null) =>
        GameEffects.Catalog(formulas ?? new FormulaEvaluator(), new EffectiveStats(RulesContent.Empty))
            .Add(new FieldsEffect(), _handler);

    private SpellRegistry Registry(
        JsonObject file, FakeLogger<SpellRegistry>? log = null, EffectCatalog? catalog = null,
        FormulaEvaluator? formulas = null)
    {
        formulas ??= new FormulaEvaluator();
        return new SpellRegistry(
            new SpellMetadataRegistry(ContentLoader.LoadSpells(Folder(file))), formulas, catalog ?? Catalog(formulas),
            log ?? new FakeLogger<SpellRegistry>());
    }

    private SpellRegistry Registry(string effect) => Registry(Spell(effect));

    /// <summary>Test ward with <see cref="Ward"/>, changed.</summary>
    private static JsonObject WardWith(Action<JsonObject> change)
    {
        var file = Spell(Ward);
        change(file["spells"]!.AsArray().Single(spell => (int)spell!["id"]! == 997)!["effects"]![0]!.AsObject());
        return file;
    }

    /// <summary>The content's spells and spell 997, test ward, an ally's spell made of these effects.</summary>
    private static JsonObject Spell(string effects)
    {
        var file = JsonNode.Parse(File.ReadAllText(
            Path.Combine(RealWorld.RepositoryRoot, "content", "spells", "spells.json")))!.AsObject();
        file["spells"]!.AsArray().Add(JsonNode.Parse(
            $$"""{"id": 997, "name": "test ward", "manaCost": 5, "targetType": "SingleAlly", "effects": [{{effects}}]}"""));
        return file;
    }

    private string Folder(string effect) => Folder(Spell(effect));

    /// <summary>The spells with test ward's one effect written exactly as given, which JSON nodes can't hold.</summary>
    private string Written(string effect)
    {
        var content = Folder(Spell("\"written\""));
        var file = Path.Combine(content, "spells", "spells.json");
        File.WriteAllText(file, File.ReadAllText(file).Replace("\"written\"", effect));
        return content;
    }

    private string Folder(JsonObject file)
    {
        var content = Directory.CreateTempSubdirectory("elitemud-effect-fields-").FullName;
        _folders.Add(content);
        Directory.CreateDirectory(Path.Combine(content, "spells"));
        File.WriteAllText(Path.Combine(content, "spells", "spells.json"), file.ToJsonString());
        return content;
    }

    /// <summary>Each field as a builder would read it: its path, purpose, whether it must be written, and its form.</summary>
    private static IEnumerable<string> Describe(EffectField field, string path)
    {
        var entries = field.GetType().IsGenericType && field.GetType().GetGenericTypeDefinition() == typeof(ListField<>);
        return field.Parts
            .SelectMany(part => Describe(part, entries ? $"{path}[]" : $"{path}.{part.Name}"))
            .Prepend($"{path}: {field.Purpose} ({(field.Required ? "required" : "optional")}; {field.Takes})");
    }

    private static WorldState TestWorld()
    {
        var rooms = new[] { new RoomDefinition(Yard, "Yard", "Gravel.", new List<ExitDefinition>()) };
        return new WorldState(
            new WorldDefinition(rooms.ToDictionary(room => room.Id)),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            rooms.ToDictionary(room => room.Id, _ => new List<MobInstance>()),
            rooms.ToDictionary(room => room.Id, _ => new List<ObjectInstance>()),
            new List<ZoneDefinition>());
    }

    /// <summary>Gives these numbers, in turn, and counts them.</summary>
    private sealed class Rolls(params int[] rolls) : Random
    {
        public int Count { get; private set; }

        public override int Next(int minValue, int maxValue) => rolls[Count++];
    }
}

/// <summary>What <c>test-misread</c> noted.</summary>
public sealed record Noted(string Note);

/// <summary><c>test-misread</c>: declares its note with a default, and reads the field it was made from.</summary>
public sealed class MisreadEffect : EffectKind<Noted, Noted>
{
    private static readonly TextField Note = new("note", "what it notes");

    public override string Kind => "test-misread";

    public override string Purpose => "reads a field it didn't declare";

    public override IReadOnlyList<EffectField> Fields => [Note.Or("")];

    protected override Noted Resolve(BoundFields fields, EffectUse use) => new(fields.Get(Note));

    protected override IEnumerable<Application.Skills.SkillMessage> Tell(Noted result, EffectUse use) => [];
}

public sealed class MisreadHandler : IEffectHandler<Noted, Noted>
{
    public Noted Apply(Noted effect, ICombatant target) => effect;
}

/// <summary>What <c>test-defaults</c> read: its fields, for the test to read.</summary>
public sealed record Defaulted(BoundFields Fields);

/// <summary><c>test-defaults</c>: takes whatever fields a test declares.</summary>
public sealed class DefaultsEffect(params EffectField[] declared) : EffectKind<Defaulted, Defaulted>
{
    public DefaultsEffect() : this([])
    {
    }

    public override string Kind => "test-defaults";

    public override string Purpose => "takes the fields a test declares";

    public override IReadOnlyList<EffectField> Fields => declared;

    protected override Defaulted Resolve(BoundFields fields, EffectUse use) => new(fields);

    protected override IEnumerable<Application.Skills.SkillMessage> Tell(Defaulted result, EffectUse use) => [];
}

/// <summary><c>test-shifting</c>: a good field the first time its fields are read, a bad one after.</summary>
public sealed class ShiftingEffect : EffectKind<Defaulted, Defaulted>
{
    public static readonly EffectField<BoundNumber<LevelInputs>> First =
        new NumberField<LevelInputs>("modifier", "a number", Randomness.Forbidden).Or(5);

    public int Reads { get; private set; }

    public override string Kind => "test-shifting";

    public override string Purpose => "declares different fields at each read";

    public override IReadOnlyList<EffectField> Fields =>
        Reads++ == 0 ? [First] : [new TextField("modifier", "text").Or(true)];

    protected override Defaulted Resolve(BoundFields fields, EffectUse use) => new(fields);

    protected override IEnumerable<Application.Skills.SkillMessage> Tell(Defaulted result, EffectUse use) => [];
}

public sealed class DefaultsHandler : IEffectHandler<Defaulted, Defaulted>
{
    public Defaulted Apply(Defaulted effect, ICombatant target) => effect;
}

/// <summary>A stat the game doesn't have, which only the catalog of one test lists.</summary>
public sealed class Luck : IModifiableStat
{
    public static string Key => "luck";

    public static int Resolve(StatReader stats, ICombatant combatant) => 0;

    public static int Base(PlayerState player) => 0;

    public static int Base(MobInstance mob) => 0;

    public static int Limit(int value, ICombatant combatant, RulesContent rules) => value;
}

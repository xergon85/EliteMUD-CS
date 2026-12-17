using System.Text.Json.Nodes;
using EliteMud.Application.Affects;
using EliteMud.Application.Session;
using EliteMud.Application.Spells;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Application.World.Validation;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace EliteMud.Tests.Spells;

/// <summary>
/// docs/intents/26-spell-content-validation.md: a builder finds every rejected spell in one run. Each case writes a
/// copy of the real content with its spell file changed, and runs it through the reader, the rules startup builds
/// (with startup's report) and --validate, which must tell the same errors, by path and reason, and no other.
/// </summary>
public sealed class SpellValidationTests : IDisposable
{
    private const string Unknown = "Sim Sala Bim Bam Bom???";
    private const string Twice = "is written twice; JSON readers disagree on which counts, so neither does";

    private readonly BuffFixture _fixture = new();
    private readonly List<string> _roots = [];

    public void Dispose()
    {
        _fixture.Dispose();
        _roots.ForEach(root => Directory.Delete(root, recursive: true));
    }

    // ===== Scenario 1: baseline =====

    /// <summary>The content as it is: all seven spells bind, nothing is found, and verification passes.</summary>
    [Fact]
    public void TheContent_HasNoSpellFinding_AndEverySpellBinds()
    {
        var rules = Check(Content(BuffFixture.SpellsFile()), []);

        Assert.Empty(rules.SpellFindings);
        Assert.Equal([1, 3, 5, 15, 16, 30, 32], rules.SpellRegistry.GetAllSpells().Select(spell => spell.Id.Value));
        Assert.Equal(0, rules.DisabledSpells);
    }

    /// <summary>A known warning alone, a missing minimumPosition, is told and leaves verification at 0.</summary>
    [Fact]
    public void AKnownWarning_Alone_PassesVerification()
    {
        var file = BuffFixture.SpellsFile();
        BuffFixture.Spell(file, 16).Remove("minimumPosition");

        var rules = Check(Content(file), []);

        var warning = Assert.Single(rules.SpellFindings);
        Assert.Equal(
            (ContentSeverity.Warning, "spells[4].minimumPosition", "has no valid minimumPosition (''); using Standing."),
            (warning.Severity, warning.Path, warning.Message));
        Assert.NotNull(rules.SpellRegistry.Find("cure light"));
    }

    /// <summary>
    /// Armor and bless written as before effects, and cure light as a version 1 heal: no finding, all cast. Written
    /// both ways, the adapters' problems keep their own words, now at the field in the file.
    /// </summary>
    [Fact]
    public void OldFormats_StillBind_AndKeepTheirDiagnostics()
    {
        var file = BuffFixture.SpellsFile();
        var armor = BuffFixture.Spell(file, 1);
        armor.Remove("effects");
        armor["mechanics"] = JsonNode.Parse("""{"durationFormula": "return 24", "armorClassBonusFormula": "return -20"}""");
        BuffFixture.Spell(file, 3).Remove("effects");
        var cure = BuffFixture.Spell(file, 16);
        cure.Remove("effects");
        cure["mechanics"] = JsonNode.Parse("""{"healingFormula": "return random(1, 8) + 1"}""");

        var rules = Check(Content(file), []);

        Assert.Equal(7, rules.SpellRegistry.GetAllSpells().Count);

        armor["mechanics"]!["healingFormula"] = "return 7";
        Check(Content(file),
        [
            ("spells[0].mechanics.durationFormula",
                "it has a mechanics.healingFormula and a mechanics.durationFormula, two ways to write what it does; keep one")
        ]);
    }

    /// <summary>
    /// Magic missile, written in code, with a mechanics.healingFormula and no effects: told at the healingFormula, which
    /// is in the file, not at effects, which isn't.
    /// </summary>
    [Fact]
    public void AnOldHeal_OnASpellWrittenInCode_IsToldAtTheHealingFormula()
    {
        var file = BuffFixture.SpellsFile();
        var missile = BuffFixture.Spell(file, 32);
        missile.Remove("effects");
        missile["mechanics"]!["healingFormula"] = "return 7";

        var rules = Check(Content(file),
            [("spells[6].mechanics.healingFormula", "it has a mechanics.healingFormula, and MagicMissileSpell is written for it in code")]);

        Assert.Null(rules.SpellRegistry.Find("magic missile"));
    }

    /// <summary>Magic missile, written in code, with an empty list of effects: still two ways to cast it, an error.</summary>
    [Fact]
    public void EmptyEffects_OnASpellWrittenInCode_IsAnError()
    {
        var file = BuffFixture.SpellsFile();
        BuffFixture.Spell(file, 32)["effects"] = new JsonArray();

        var rules = Check(Content(file),
            [("spells[6].effects", "it has effects, and MagicMissileSpell is written for it in code")]);

        Assert.Null(rules.SpellRegistry.Find("magic missile"));
    }

    /// <summary>
    /// A formula of armor or cure light written the old way, broken: --validate names it where it is written,
    /// mechanics.durationFormula or mechanics.healingFormula.
    /// </summary>
    [Theory]
    [InlineData(1, "durationFormula", "armor.mechanics.durationFormula")]
    [InlineData(1, "armorClassBonusFormula", "armor.mechanics.armorClassBonusFormula")]
    [InlineData(16, "healingFormula", "cure light.mechanics.healingFormula")]
    public void AnOldFormula_IsToldWhereItIsWritten(int id, string field, string name)
    {
        var file = BuffFixture.SpellsFile();
        var spell = BuffFixture.Spell(file, id);
        spell.Remove("effects");
        spell["mechanics"] = id == 1
            ? JsonNode.Parse("""{"durationFormula": "return 24", "armorClassBonusFormula": "return -20"}""")
            : new JsonObject();
        spell["mechanics"]![field] = "return level +";
        var content = Content(file);

        var output = new StringWriter();
        Assert.Equal(1, ServerBootstrap.ValidateContent(content, output));

        Assert.Contains(output.ToString().Split(Environment.NewLine),
            line => line.StartsWith($"Error\tBroken formula\tLua syntax error in formula {name} "));
    }

    /// <summary>
    /// The registry tells what it refuses only as findings, which startup logs once each (ReportSpells): it takes no
    /// logger to tell them a second time.
    /// </summary>
    [Fact]
    public void TheRegistry_TellsByFindingsOnly()
    {
        Assert.All(typeof(SpellRegistry).GetConstructors(), constructor => Assert.DoesNotContain(
            constructor.GetParameters(), parameter => typeof(ILogger).IsAssignableFrom(parameter.ParameterType)));
    }

    // ===== Scenario 2: one run, several mistakes =====

    /// <summary>
    /// Four mistakes in four entries, the last in bless moved to the end: all four, at their indexed paths, in one run.
    /// The other spells cast, and bless gives no bonus.
    /// </summary>
    [Fact]
    public async Task FourMistakes_AreAllFound_AndTheirSiblingsStillCast()
    {
        var file = BuffFixture.SpellsFile();
        var spells = file["spells"]!.AsArray();
        var bless = BuffFixture.Spell(file, 3);
        spells.Remove(bless);
        spells.Add(bless);
        BuffFixture.Spell(file, 16)["manaCost"] = new JsonObject();
        var hands = BuffFixture.Spell(file, 5);
        hands.Remove("school");
        hands["__twice"] = 1;
        var bolt = BuffFixture.Spell(file, 30)["classRestrictions"]![0]!.AsObject();
        bolt["minLevle"] = bolt["minLevel"]!.DeepClone();
        bolt.Remove("minLevel");
        bless["effects"]![0]!["modifiers"]![1]!["stat"] = "saving_magci";
        var text = file.ToJsonString().Replace("\"__twice\":1", "\"school\":\"Evocation\",\"school\":\"Fire\"");

        var content = Content(text);
        var rules = Check(content,
        [
            ("spells[1].school", Twice),
            ("spells[3].manaCost", "is an object; it takes a whole number"),
            ("spells[4].classRestrictions[0].minLevle", "isn't a field of a class restriction"),
            ("spells[6].effects[0].modifiers[1].stat",
                "effects[0].modifiers[1].stat (apply_affect) is 'saving_magci', which is no stat")
        ]);

        Assert.Equal([1, 15, 32], rules.SpellRegistry.GetAllSpells().Select(spell => spell.Id.Value));
        Assert.Equal(4, rules.DisabledSpells);
        var game = _fixture.Game(ContentLoader.LoadSpells(content).ToDictionary());
        var hero = _fixture.Player(game, "Hero", 10, 1, 3);
        var player = hero.Context.Player;
        await game.Type(hero, "cast 'bless'");
        await game.Type(hero, "cast 'armor'");

        Assert.Equal(Unknown, hero.Lines()[0]);
        Assert.Equal([TestAffects.ArmorSource], player.Affects.Select(affect => affect.Source));
        var stats = new EffectiveStats(RulesContent.Empty);
        Assert.Equal((0, 0), (stats.Breakdown<Hitroll>(player).Affects, stats.Breakdown<SavingMagic>(player).Affects));
    }

    // ===== Scenario 3: a typo that looks valid =====

    /// <summary>renewel, which would otherwise leave the copy renewing by the default: the copy is out, at the typo.</summary>
    [Fact]
    public void AMisspelledRenewal_IsAnError_AtTheMisspelling()
    {
        var file = BuffFixture.SpellsFile();
        BuffFixture.CopyOfBless(file, 990, "test blessing", BlessEffect().Replace("\"renewal\"", "\"renewel\""));

        var rules = Check(Content(file),
            [("spells[7].effects[0].renewel", "effects[0] (apply_affect) has 'renewel', which apply_affect doesn't take")]);

        Assert.Null(rules.SpellRegistry.Find("990"));
    }

    /// <summary>Renewal left out is the default, average: 2 hours left and a fresh 6 renew to 4.</summary>
    [Fact]
    public async Task RenewalLeftOut_IsAverage()
    {
        var file = BuffFixture.SpellsFile();
        BuffFixture.CopyOfBless(file, 990, "test blessing", BlessEffect().Replace("\"renewal\": \"average\",", ""));
        var content = Content(file);
        Check(content, []);
        var game = _fixture.Game(ContentLoader.LoadSpells(content).ToDictionary());
        var hero = _fixture.Player(game, "Hero", 10, 990);

        await game.Type(hero, "cast 990");
        for (var tick = 0; tick < 4; tick++)
        {
            game.Regenerate();
        }

        hero.Context.Player.WaitState = 0;
        await game.Type(hero, "cast 990");

        Assert.Equal(4, Assert.Single(hero.Context.Player.Affects).DurationHours);
    }

    /// <summary>A field no spell or mechanics takes is an error at it, and the copy is out.</summary>
    [Theory]
    [InlineData("manaCots", null, "spells[7].manaCots", "isn't a field of a spell")]
    [InlineData("mechanics", """{"nte": "a note"}""", "spells[7].mechanics.nte", "isn't a field of mechanics")]
    public void AnUnknownField_OfASpellOrItsMechanics_IsAnError(string field, string? value, string path, string why)
    {
        var file = BuffFixture.SpellsFile();
        var copy = BuffFixture.CopyOfBless(file, 990, "test blessing", BlessEffect());
        copy[field] = value is null ? 8 : JsonNode.Parse(value);

        var rules = Check(Content(file), [(path, why)]);

        Assert.Null(rules.SpellRegistry.Find("990"));
    }

    // ===== Scenario 4: conflicting IDs =====

    /// <summary>
    /// Two entries with bless's id, either way round, one of them broken too: both places are told, and neither bless
    /// counts.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void TwoBlesses_AreBothOut_AndBothTold(bool first, bool broken)
    {
        var file = BuffFixture.SpellsFile();
        var copy = BuffFixture.Spell(file, 3).DeepClone().AsObject();
        copy["name"] = "bless copy";
        if (broken)
        {
            copy["manaCost"] = "8";
        }

        file["spells"]!.AsArray().Insert(first ? 0 : 7, copy);
        var (original, again) = first ? ("spells[2]", "spells[0]") : ("spells[1]", "spells[7]");

        var rules = Check(Content(file),
        [
            ($"{original}.id", $"is 3, as at {again}; no spell with this id counts until only one has it"),
            ($"{again}.id", $"is 3, as at {original}; no spell with this id counts until only one has it"),
            .. broken ? new[] { ($"{again}.manaCost", "is text; it takes a whole number") } : []
        ]);

        Assert.Null(rules.SpellRegistry.Find("3"));
        Assert.Null(rules.Spells.Get(new SpellId(3)));
        Assert.Equal([1, 5, 15, 16, 30, 32], rules.SpellRegistry.GetAllSpells().Select(spell => spell.Id.Value));
    }

    /// <summary>Two magic missiles, or none: the game starts without it, the class unmade, and the rest cast.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MagicMissile_TwiceOrMissing_StaysOut_WithoutAConstructorException(bool twice)
    {
        var file = BuffFixture.SpellsFile();
        var missile = BuffFixture.Spell(file, 32);
        if (twice)
        {
            var copy = missile.DeepClone().AsObject();
            copy["name"] = "missile copy";
            file["spells"]!.AsArray().Add(copy);
        }
        else
        {
            file["spells"]!.AsArray().Remove(missile);
        }

        var content = Content(file);
        var rules = Check(content, twice
            ?
            [
                ("spells[6].id", "is 32, as at spells[7]; no spell with this id counts until only one has it"),
                ("spells[7].id", "is 32, as at spells[6]; no spell with this id counts until only one has it")
            ]
            : []);

        var leftOut = Assert.Single(rules.SpellFindings, finding => finding.Severity == ContentSeverity.Warning);
        Assert.Equal((SpellFinding.LeftOut, 32, "MagicMissileSpell is written for it in code, and the content has no definition of it to use"),
            (leftOut.Category, leftOut.Id, leftOut.Message));
        Assert.Null(rules.SpellRegistry.Find("32"));
        var game = _fixture.Game(ContentLoader.LoadSpells(content).ToDictionary());
        var hero = _fixture.Player(game, "Hero", 10, 1);
        await game.Type(hero, "cast 'armor'");
        Assert.Single(hero.Context.Player.Affects);
    }

    // ===== Scenario 5: what survives =====

    /// <summary>
    /// A copy known at 80% with its gain time, broken and then repaired: while broken neither cast nor setspell has
    /// it, spells still shows it, and the save keeps it; repaired, it returns as it was, and casts.
    /// </summary>
    [Fact]
    public async Task ASpellBrokenAndRepaired_ComesBackAsItWas()
    {
        var gained = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
        var good = BuffFixture.SpellsFile();
        BuffFixture.CopyOfBless(good, 990, "test blessing", BlessEffect());
        var broken = BuffFixture.SpellsFile();
        BuffFixture.CopyOfBless(broken, 990, "test blessing", BlessEffect().Replace("\"hitroll\"", "\"hitrol\""));
        var character = BuffFixture.Character(null);
        var learner = new PlayerState(1, "Hero", BuffFixture.Yard, 10, "cleric", "human", sex: 1);
        learner.SetSpell(new SpellId(990), 80);
        learner.SetSpellgainTime(new SpellId(990), gained);
        CharacterMapper.UpdateCharacterFromPlayerState(character, learner);

        var brokenContent = Content(broken);
        Check(brokenContent,
            [("spells[7].effects[0].modifiers[0].stat", "effects[0].modifiers[0].stat (apply_affect) is 'hitrol', which is no stat")]);
        var game = _fixture.Game(ContentLoader.LoadSpells(brokenContent).ToDictionary(), admin: true);
        var hero = _fixture.Join(game, Load(character, game));
        await game.Type(hero, "cast 'test blessing'");
        await game.Type(hero, "setspell 'test blessing' 50");
        await game.Type(hero, "spells");

        var lines = hero.Lines();
        Assert.Equal([Unknown, "Unknown spell: test blessing"], lines.Take(2));
        Assert.Contains(lines, line => line.Contains("test blessing"));
        Assert.Empty(hero.Context.Player.Affects);
        game.Leave(hero);
        CharacterMapper.UpdateCharacterFromPlayerState(character, hero.Context.Player);

        var goodContent = Content(good);
        Check(goodContent, []);
        var repaired = _fixture.Game(ContentLoader.LoadSpells(goodContent).ToDictionary());
        var back = _fixture.Join(repaired, Load(character, repaired));
        Assert.Equal(80, back.Context.Player.GetSpell(new SpellId(990)));
        Assert.Equal(gained, back.Context.Player.GetAllSpellgainTimes()[new SpellId(990)]);
        await repaired.Type(back, "cast 'test blessing'");
        Assert.Single(back.Context.Player.Affects);
    }

    // ===== Scenario 6: independent checks =====

    /// <summary>No grouped zones and a bad spell: verification tells both, and counts both.</summary>
    [Fact]
    public void NoZones_AndABadSpell_AreBothTold()
    {
        var file = BuffFixture.SpellsFile();
        BuffFixture.Spell(file, 16)["manaCost"] = new JsonObject();
        var content = Content(file, zones: false);
        var output = new StringWriter();

        var errors = ServerBootstrap.ValidateContent(content, output);

        Assert.Equal(2, errors);
        var lines = output.ToString().Split(Environment.NewLine);
        Assert.Contains(lines, line => line.StartsWith("Error\tNo world content\t"));
        Assert.Contains(
            "Error\tMalformed spell\tspells/spells.json, spells[4].manaCost (spell 16 'cure light')\tis an object; it takes a whole number",
            lines);
    }

    /// <summary>
    /// No world, no skills/skills.json and a spell with a mistake: --validate tells all three, the skills as one error
    /// rather than stopping at the first skill class that finds no metadata.
    /// </summary>
    [Fact]
    public void NoZones_NoSkills_AndABadSpell_AreAllTold()
    {
        var file = BuffFixture.SpellsFile();
        BuffFixture.Spell(file, 16)["manaCost"] = new JsonObject();
        var content = Content(file, zones: false);
        Directory.Delete(Path.Combine(content, "skills"));

        var output = new StringWriter();
        var errors = ServerBootstrap.ValidateContent(content, output);

        var lines = output.ToString().Split(Environment.NewLine);
        Assert.Contains(lines, line => line.StartsWith("Error\tNo world content\t"));
        Assert.Contains(lines, line => line.StartsWith("Error\tBroken rules content\tskills/skills.json: ")
                                       && line.Contains("skill metadata not found in registry"));
        Assert.Contains("Error\tMalformed spell\tspells/spells.json, spells[4].manaCost (spell 16 'cure light')\t" +
                        "is an object; it takes a whole number", lines);
        Assert.Equal(3, errors);
    }

    /// <summary>A file that isn't JSON: the file and where the parser stopped; the world is still checked.</summary>
    [Fact]
    public void AFileThatIsNotJson_IsToldWithItsLine_AndTheRestIsChecked()
    {
        var content = Content("{\n  \"version\": 2,\n  \"spells\": [\n    { \"id\": 1, }\n  ]\n}");

        var rules = Check(content, [("", "isn't JSON at line 4, column 16: The JSON object contains a trailing comma at the end which is not supported in this mode. Change the reader options.")]);

        Assert.Equal(3, rules.SpellFindings.Count(finding => finding.Category == SpellFinding.LeftOut));
        Assert.Equal(SpellFinding.MalformedFile, rules.SpellFindings[0].Category);
        var output = new StringWriter();
        ServerBootstrap.ValidateContent(content, output);
        Assert.Contains("Exit leads nowhere", output.ToString());
    }

    /// <summary>The spells as something other than a list: told at spells, and nothing else stops.</summary>
    [Fact]
    public void SpellsThatAreNotAList_AreToldAtSpells()
    {
        Check(Content("""{"version": 2, "spells": {"id": 1, "name": "armor"}}"""),
            [("spells", "is an object; it takes a list of spells")]);
    }

    // ===== Every level the reader reads =====

    /// <summary>The file as a whole: each mistake told once, at its path.</summary>
    [Theory]
    [InlineData("""[]""", "", "is a list; it takes an object with version, description and spells")]
    [InlineData("""{"version": 2}""", "", "has no spells, the list of spells")]
    [InlineData("""{"version": 2, "spells": null}""", "spells", "is null; it takes a list of spells")]
    [InlineData("""{"version": "2", "spells": []}""", "version", "is text; it takes a whole number")]
    [InlineData("""{"version": 2, "description": 1, "spells": []}""", "description", "is 1; it takes text")]
    [InlineData("""{"version": 2, "spells": [], "spels": []}""", "spels", "isn't a field of the spell file")]
    [InlineData("""{"version": 2, "spells": [], "spells": []}""", "spells", Twice)]
    public void TheFile_IsChecked(string text, string path, string why)
    {
        var rules = Check(Content(text, zones: false), [(path, why)], world: 1);

        Assert.All(rules.SpellFindings.Where(finding => finding.Severity == ContentSeverity.Error),
            finding => Assert.Equal(SpellFinding.MalformedFile, finding.Category));
    }

    /// <summary>
    /// A copy of bless, at spells[7], with one value of the wrong type or one entry that isn't what it should be: only
    /// that, at its path; the copy is out and the other spells cast.
    /// </summary>
    [Theory]
    [InlineData("id", "\"990\"", "spells[7].id", "is text; it takes a whole number")]
    [InlineData("id", "null", "spells[7].id", "is null; it takes a whole number")]
    [InlineData("name", "5", "spells[7].name", "is 5; it takes text")]
    [InlineData("description", "[]", "spells[7].description", "is a list; it takes text")]
    [InlineData("type", "{}", "spells[7].type", "is an object; it takes text")]
    [InlineData("school", "true", "spells[7].school", "is true; it takes text")]
    [InlineData("minimumLevel", "\"1\"", "spells[7].minimumLevel", "is text; it takes a whole number")]
    [InlineData("manaCost", "1.5", "spells[7].manaCost", "is 1.5; it takes a whole number")]
    [InlineData("castTimeRounds", "null", "spells[7].castTimeRounds", "is null; it takes a whole number")]
    [InlineData("waitStateRounds", "3000000000", "spells[7].waitStateRounds", "is 3000000000; it takes a whole number")]
    [InlineData("targetType", "1", "spells[7].targetType", "is 1; it takes text")]
    [InlineData("minimumPosition", "8", "spells[7].minimumPosition", "is 8; it takes text")]
    [InlineData("classRestrictions", "{}", "spells[7].classRestrictions", "is an object; it takes a list of class restrictions")]
    [InlineData("classRestrictions", "[5]", "spells[7].classRestrictions[0]", "is 5; it takes an object with class, minLevel, maxProficiency and difficulty")]
    [InlineData("classRestrictions[0].class", "1", "spells[7].classRestrictions[0].class", "is 1; it takes text")]
    [InlineData("classRestrictions[0].minLevel", "\"3\"", "spells[7].classRestrictions[0].minLevel", "is text; it takes a whole number, or null")]
    [InlineData("classRestrictions[0].maxProficiency", "null", "spells[7].classRestrictions[0].maxProficiency", "is null; it takes a whole number")]
    [InlineData("classRestrictions[0].difficulty", "[]", "spells[7].classRestrictions[0].difficulty", "is a list; it takes a whole number")]
    [InlineData("classRestrictions[0].level", "3", "spells[7].classRestrictions[0].level", "isn't a field of a class restriction")]
    [InlineData("mechanics", "[]", "spells[7].mechanics", "is a list; it takes an object")]
    [InlineData("mechanics", """{"note": 1}""", "spells[7].mechanics.note", "is 1; it takes text")]
    [InlineData("mechanics", """{"damageFormula": 2}""", "spells[7].mechanics.damageFormula", "is 2; it takes text")]
    [InlineData("effects", "{}", "spells[7].effects", "is an object; it takes a list of effects")]
    [InlineData("effects", "\"heal\"", "spells[7].effects", "is text; it takes a list of effects")]
    public void EachValue_IsChecked(string field, string value, string path, string why)
    {
        var file = BuffFixture.SpellsFile();
        var copy = BuffFixture.CopyOfBless(file, 990, "test blessing", BlessEffect());
        Set(copy, field, JsonNode.Parse(value));

        var rules = Check(Content(file, zones: false), [(path, why)], world: 1);

        Assert.Null(rules.SpellRegistry.Find("990"));
        Assert.Equal(7, rules.SpellRegistry.GetAllSpells().Count);
    }

    /// <summary>
    /// A field written in another case is read, and its error is at the field as written: of a spell, of its
    /// mechanics, of a class restriction, and of a field written twice (its first copy).
    /// </summary>
    [Theory]
    [InlineData("", "manaCost", "\"ManaCost\": {}", "spells[2].ManaCost", "is an object; it takes a whole number")]
    [InlineData("mechanics", "damageFormula", "\"DamageFormula\": 5", "spells[2].mechanics.DamageFormula", "is 5; it takes text")]
    [InlineData("classRestrictions[0]", "maxProficiency", "\"MaxProficiency\": \"x\"",
        "spells[2].classRestrictions[0].MaxProficiency", "is text; it takes a whole number")]
    [InlineData("", "manaCost", "\"ManaCost\": 5, \"manaCost\": 5", "spells[2].ManaCost", Twice)]
    public void AFieldInAnotherCase_IsToldAsWritten(string inside, string field, string written, string path, string why)
    {
        var file = BuffFixture.SpellsFile();
        var hands = BuffFixture.Spell(file, 5);
        var owner = inside.Length == 0 ? hands : Step(hands, inside)!.AsObject();
        owner.Remove(field);
        owner["__here"] = 1;
        var content = Content(file.ToJsonString().Replace("\"__here\":1", written));

        var rules = Check(content, [(path, why)]);

        Assert.Equal(path, Assert.Single(ContentLoader.ReadSpells(content).Findings).Path);
        Assert.Null(rules.SpellRegistry.Find("burning hands"));
    }

    /// <summary>
    /// A targetType that names no target, written in code (magic missile) or made of effects (cure light), is an error
    /// at it, and the spell is out. Names only: "999" would parse as an enum value that isn't one.
    /// </summary>
    [Theory]
    [InlineData(32, "spells[6].targetType", "SingleEnmey")]
    [InlineData(32, "spells[6].targetType", "999")]
    [InlineData(32, "spells[6].targetType", "")]
    [InlineData(16, "spells[4].targetType", "SingleEnmey")]
    [InlineData(16, "spells[4].targetType", "2")]
    public void ATargetTypeThatIsNone_IsAnError_AtIt(int id, string path, string target)
    {
        var file = BuffFixture.SpellsFile();
        BuffFixture.Spell(file, id)["targetType"] = target;

        var rules = Check(Content(file),
            [(path, $"is '{target}'; it takes one of Self, SingleEnemy, SingleAlly, AreaEnemy, AreaAlly, Room")]);

        Assert.Null(rules.SpellRegistry.Find(id.ToString()));
        Assert.Equal(6, rules.SpellRegistry.GetAllSpells().Count);
    }

    /// <summary>Every target a damage spell written in code can't take, missing and null included, on each of them.</summary>
    public static TheoryData<int, string, string, string?> WrongTargets()
    {
        var data = new TheoryData<int, string, string, string?>();
        foreach (var (id, at, spell) in new[]
                 {
                     (5, "spells[2]", "BurningHandsSpell"), (30, "spells[5]", "LightningBoltSpell"),
                     (32, "spells[6]", "MagicMissileSpell")
                 })
        {
            foreach (var written in new[] { null, "null", "Self", "SingleAlly", "AreaEnemy", "AreaAlly", "Room" })
            {
                data.Add(id, at, spell, written);
            }
        }

        return data;
    }

    /// <summary>
    /// A damage spell written in code is cast at an enemy: a targetType missing, null or another one leaves it out, an
    /// error at its targetType saying what it is and what the spell takes; the other six cast.
    /// </summary>
    [Theory]
    [MemberData(nameof(WrongTargets))]
    public void ASpellWrittenInCode_TakesOnlyItsTarget(int id, string at, string spell, string? written)
    {
        var file = BuffFixture.SpellsFile();
        var entry = BuffFixture.Spell(file, id);
        entry.Remove("targetType");
        if (written is not null)
        {
            entry["targetType"] = written == "null" ? null : written;
        }

        var given = written switch { null => "is missing", "null" => "is null", _ => $"is '{written}'" };
        var rules = Check(Content(file), [($"{at}.targetType", $"{given}; {spell} is written for SingleEnemy")]);

        Assert.Null(rules.SpellRegistry.Find(id.ToString()));
        Assert.Equal(6, rules.SpellRegistry.GetAllSpells().Count);
        Assert.Equal(1, rules.DisabledSpells);
    }

    /// <summary>The target as written, in another case: told there; and singleenemy, in another case, is SingleEnemy.</summary>
    [Fact]
    public void ASpellsTarget_IsToldAsWritten_AndReadWithoutRegardToCase()
    {
        var file = BuffFixture.SpellsFile();
        var missile = BuffFixture.Spell(file, 32);
        missile.Remove("targetType");
        missile["TargetType"] = "Self";
        BuffFixture.Spell(file, 30)["targetType"] = "singleenemy";

        var rules = Check(Content(file), [("spells[6].TargetType", "is 'Self'; MagicMissileSpell is written for SingleEnemy")]);

        Assert.NotNull(rules.SpellRegistry.Find("lightning bolt"));
    }

    /// <summary>
    /// What binding an effect spell finds is told at the field as written too: TargetType that effects can't be used
    /// at, and Effects with two.
    /// </summary>
    [Theory]
    [InlineData("TargetType", "\"SingleEnemy\"", "spells[4].TargetType",
        "effects are for targetType SingleAlly for now, not 'SingleEnemy'")]
    [InlineData("Effects", "[{\"kind\": \"heal\", \"amount\": 1}, {\"kind\": \"heal\", \"amount\": 2}]",
        "spells[4].Effects", "a spell has one effect for now, and this one has 2")]
    public void WhatBindingFinds_IsToldAsWritten(string field, string value, string path, string why)
    {
        var file = BuffFixture.SpellsFile();
        var cure = BuffFixture.Spell(file, 16);
        cure.Remove(field.ToLowerInvariant()[..1] + field[1..]);
        cure[field] = JsonNode.Parse(value);

        Check(Content(file), [(path, why)]);
    }

    /// <summary>
    /// Magic missile written for the caster: neither setspell nor cast, by number or name, at a guard or none, has it.
    /// No mana, no wait, no gain, no fight, and the player stays.
    /// </summary>
    [Fact]
    public async Task ASpellWithTheWrongTarget_CantBeGrantedOrCast()
    {
        var file = BuffFixture.SpellsFile();
        BuffFixture.Spell(file, 32)["targetType"] = "Self";
        var game = _fixture.Game(ContentLoader.LoadSpells(Content(file)).ToDictionary(), admin: true);
        var guard = _fixture.Guard();
        var hero = _fixture.Player(game, "Hero", 10, 32);
        var player = hero.Context.Player;
        player.SetSpell(new SpellId(32), 60);
        var hitPoints = guard.HitPoints;

        var outcomes = new List<object>();
        foreach (var line in new[] { "cast 32 guard", "cast 'magic missile' guard", "cast 32", "cast 'magic missile'" })
        {
            outcomes.Add(await game.Type(hero, line));
        }

        outcomes.Add(await game.Type(hero, "setspell 'magic missile' 90"));

        Assert.All(outcomes, outcome => Assert.Equal("Continue", outcome.ToString()));
        Assert.Equal([Unknown, Unknown, Unknown, Unknown, "Unknown spell: magic missile"], hero.Lines().Take(5));
        Assert.Equal((100, 0, 60), (player.Mana, player.WaitState, player.GetSpell(new SpellId(32))));
        Assert.Equal((null, null, hitPoints), (player.Fighting, guard.Fighting, guard.HitPoints));
    }

    /// <summary>Magic missile with a misspelled targetType, cast by number and by name: unknown, and the player stays.</summary>
    [Fact]
    public async Task ASpellWithATargetTypeThatIsNone_CantBeCast_AndThePlayerStays()
    {
        var file = BuffFixture.SpellsFile();
        BuffFixture.Spell(file, 32)["targetType"] = "SingleEnmey";
        var game = _fixture.Game(ContentLoader.LoadSpells(Content(file)).ToDictionary());
        var hero = _fixture.Player(game, "Hero", 10, 32, 1);

        var outcomes = new List<object>
        {
            await game.Type(hero, "cast 32"),
            await game.Type(hero, "cast 'magic missile'")
        };
        hero.Context.Player.WaitState = 0;
        outcomes.Add(await game.Type(hero, "cast 'armor'"));

        Assert.All(outcomes, outcome => Assert.Equal("Continue", outcome.ToString()));
        Assert.Equal([Unknown, Unknown], hero.Lines().Take(2));
        Assert.Equal([TestAffects.ArmorSource], hero.Context.Player.Affects.Select(affect => affect.Source));
    }

    /// <summary>
    /// Names written in another case all the way down, Spells, Effects, MinimumPosition, ClassRestrictions and Class:
    /// each finding's path is as written.
    /// </summary>
    [Fact]
    public void PathsInAnotherCase_AreToldAsWritten_AllTheWayDown()
    {
        var file = BuffFixture.SpellsFile();
        static void Rename(JsonObject owner, string from, string to)
        {
            var value = owner[from];
            owner.Remove(from);
            owner[to] = value;
        }

        var bless = BuffFixture.Spell(file, 3);
        bless["effects"]![0]!["modifiers"]![0]!["stat"] = "hitrol";
        Rename(bless, "effects", "Effects");
        var cure = BuffFixture.Spell(file, 16);
        cure.Remove("minimumPosition");
        cure["MinimumPosition"] = "Figthing";
        var armor = BuffFixture.Spell(file, 1);
        var again = armor["classRestrictions"]![0]!.DeepClone().AsObject();
        Rename(again, "class", "Class");
        armor["classRestrictions"]!.AsArray().Add(again);
        Rename(armor, "classRestrictions", "ClassRestrictions");
        Rename(file, "spells", "Spells");
        var last = armor["ClassRestrictions"]!.AsArray().Count - 1;

        var rules = Check(Content(file),
        [
            ($"Spells[0].ClassRestrictions[{last}].Class", "is 'magic-user', already restricted at ClassRestrictions[0]"),
            ("Spells[1].Effects[0].modifiers[0].stat", "Effects[0].modifiers[0].stat (apply_affect) is 'hitrol', which is no stat")
        ]);

        Assert.Equal(("Spells[4].MinimumPosition", "has no valid minimumPosition ('Figthing'); using Standing."),
            Assert.Single(rules.SpellFindings, finding => finding.Severity == ContentSeverity.Warning) is var warning
                ? (warning.Path, warning.Message)
                : default);
    }

    /// <summary>An entry that isn't an object, or has no id: told at the entry.</summary>
    [Theory]
    [InlineData("5", "is 5; it takes an object, one spell")]
    [InlineData("""{"name": "nameless"}""", "has no id")]
    [InlineData("""{"id": 990, "name": "twice", "name": "again"}""", "spells[7].name")]
    public void EachEntry_IsChecked(string entry, string why)
    {
        var file = BuffFixture.SpellsFile();
        file["spells"]!.AsArray().Add(JsonNode.Parse(entry));
        var text = entry.Contains("again")
            ? file.ToJsonString().Replace("\"name\":\"twice\"", "\"name\":\"twice\",\"name\":\"again\"")
            : file.ToJsonString();

        Check(Content(text, zones: false), [why.StartsWith("spells") ? (why, Twice) : ("spells[7]", why)], world: 1);
    }

    /// <summary>
    /// Text JSON allows but no string can hold, an escaped lone surrogate, as a value or a field's name: an error at it,
    /// and the entry is out; in the envelope, the file.
    /// </summary>
    [Theory]
    [InlineData("""{"id": 990, "name": "\uD800"}""", "spells[7].name", false)]
    [InlineData("""{"id": 990, "\uD800": 1}""", "spells[7]", true)]
    [InlineData("""{"id": 990, "effects": [{"kind": "heal", "amount": "\uD800"}]}""", "spells[7].effects[0].amount", false)]
    [InlineData("""{"id": 990, "effects": [{"kind": "heal", "\uD800": 1}]}""", "spells[7].effects[0]", false)]
    public void TextThatIsNotUnicode_IsAnError_AtIt(string entry, string path, bool name)
    {
        var file = BuffFixture.SpellsFile();
        file["spells"]!.AsArray().Add(JsonNode.Parse("{}"));
        var text = file.ToJsonString().Replace("{}]", entry + "]");

        var rules = Check(Content(text, zones: false), [(path, name ? "has a field name that isn't valid Unicode, such as a lone \\uD800" : "is text that isn't valid Unicode, such as a lone \\uD800")], world: 1);
        Assert.Equal(7, rules.SpellRegistry.GetAllSpells().Count);
        Assert.Equal(990, Assert.Single(rules.SpellFindings, finding => finding.Path == path).Id);

        var envelope = BuffFixture.SpellsFile().ToJsonString()
            .Replace("\"description\":\"Spell metadata for EliteMUD\"", "\"description\":\"\\uD800\"")
            .Replace("\"version\":2", "\"version\":\"2\"");
        rules = Check(Content(envelope, zones: false),
            [("description", "is text that isn't valid Unicode, such as a lone \\uD800"), ("version", "is text; it takes a whole number")], world: 1);
        Assert.Equal(7, rules.SpellRegistry.GetAllSpells().Count);
    }

    /// <summary>
    /// A spell file that can't be read (here a folder in its place), or whose UTF-8 isn't valid, is an error at the
    /// file or at that text, and the rest is checked.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFileThatCantBeRead_IsAnError(bool folder)
    {
        var content = Content("{}", zones: false);
        var path = Path.Combine(content, "spells", "spells.json");
        File.Delete(path);
        if (folder)
        {
            Directory.CreateDirectory(path);
        }
        else
        {
            File.WriteAllBytes(path, [.. "{\"version\": 2, \"description\": \""u8, 0xC3, 0x28, .. "\", \"spells\": []}"u8]);
        }

        var finding = Assert.Single(ContentLoader.ReadSpells(content).Findings);
        Assert.Equal((SpellFinding.MalformedFile, folder ? "" : "description"), (finding.Category, finding.Path));
        Assert.StartsWith(folder ? "can't be read: " : "is text that isn't valid Unicode", finding.Message);
        Assert.Equal(2, ServerBootstrap.ValidateContent(content, new StringWriter()));
    }

    /// <summary>
    /// A class restricted twice in one spell is an error at the second, as a field written twice: entry order would
    /// otherwise pick its maxProficiency. The spell is left out; the rest still cast.
    /// </summary>
    [Fact]
    public void AClassRestrictedTwice_IsAnError_AndTheSpellIsOut()
    {
        var file = BuffFixture.SpellsFile();
        BuffFixture.Spell(file, 3)["classRestrictions"]!.AsArray().Add(JsonNode.Parse(
            """{"class": "cleric", "minLevel": 3, "maxProficiency": 10, "difficulty": 6}"""));

        var rules = Check(Content(file),
            [("spells[1].classRestrictions[3].class", "is 'cleric', already restricted at classRestrictions[0]")]);

        Assert.Null(rules.SpellRegistry.Find("bless"));
        Assert.Equal(6, rules.SpellRegistry.GetAllSpells().Count);
        Assert.Equal(1, rules.DisabledSpells);
    }

    /// <summary>A class restriction that names no class, missing, null, empty or blank: an error at its class.</summary>
    [Theory]
    [InlineData(null, "has no class; a class restriction names the class it is for")]
    [InlineData("null", "is null; it takes the name of a class")]
    [InlineData("\"\"", "is blank; it takes the name of a class")]
    [InlineData("\"  \"", "is blank; it takes the name of a class")]
    public void AClassRestriction_WithoutAClass_IsAnError(string? written, string why)
    {
        var file = BuffFixture.SpellsFile();
        var restriction = BuffFixture.Spell(file, 3)["classRestrictions"]![1]!.AsObject();
        restriction.Remove("class");
        if (written is not null)
        {
            restriction["class"] = JsonNode.Parse(written);
        }

        var rules = Check(Content(file), [("spells[1].classRestrictions[1].class", why)]);

        Assert.Null(rules.SpellRegistry.Find("bless"));
        Assert.Equal(6, rules.SpellRegistry.GetAllSpells().Count);
    }

    /// <summary>
    /// Classes are looked up as written, so "Cleric" beside "cleric" is no repeat but a class that doesn't exist: the
    /// existing class check refuses it, as one error in --validate and at startup.
    /// </summary>
    [Fact]
    public void AClassRestrictedTwice_InAnotherCase_IsAClassThatDoesNotExist()
    {
        var file = BuffFixture.SpellsFile();
        BuffFixture.Spell(file, 3)["classRestrictions"]!.AsArray().Add(JsonNode.Parse(
            """{"class": "Cleric", "minLevel": 3, "maxProficiency": 10, "difficulty": 6}"""));
        var content = Content(file);

        Assert.Empty(ContentLoader.ReadSpells(content).Findings);
        var output = new StringWriter();
        Assert.Equal(1, ServerBootstrap.ValidateContent(content, output));
        Assert.Contains("spell 'bless': class 'Cleric' doesn't exist", output.ToString());
        Assert.Throws<ContentConfigurationException>(
            () => ServerBootstrap.StopOnBrokenRules(ServerBootstrap.BuildRules(content)));
    }

    /// <summary>A copy of bless whose id is written Id: the duplicate is told at Id, as written.</summary>
    [Fact]
    public void ADuplicateId_IsToldAsWritten()
    {
        var file = BuffFixture.SpellsFile();
        var copy = BuffFixture.Spell(file, 3).DeepClone().AsObject();
        copy.Remove("id");
        copy["Id"] = 3;
        copy["name"] = "bless copy";
        file["spells"]!.AsArray().Add(copy);

        Check(Content(file),
        [
            ("spells[1].id", "is 3, as at spells[7]; no spell with this id counts until only one has it"),
            ("spells[7].Id", "is 3, as at spells[1]; no spell with this id counts until only one has it")
        ]);
    }

    /// <summary>
    /// An entry with text that isn't Unicode, or with its id written twice alike, still claims it: it and bless are
    /// both out.
    /// </summary>
    [Theory]
    [InlineData("""{"Id": 3, "name": "\uD800"}""", "spells[7].name", "is text that isn't valid Unicode, such as a lone \\uD800", "Id")]
    [InlineData("""{"id": 3, "Id": 3}""", "spells[7].id", Twice, "id")]
    public void ABrokenEntry_StillClaimsItsId(string entry, string path, string why, string written)
    {
        var file = BuffFixture.SpellsFile();
        file["spells"]!.AsArray().Add(JsonNode.Parse("{}"));
        var text = file.ToJsonString().Replace("{}]", entry + "]");

        var rules = Check(Content(text, zones: false),
        [
            (path, why),
            ("spells[1].id", "is 3, as at spells[7]; no spell with this id counts until only one has it"),
            ($"spells[7].{written}", "is 3, as at spells[1]; no spell with this id counts until only one has it")
        ], world: 1);

        Assert.Null(rules.SpellRegistry.Find("bless"));
    }

    /// <summary>
    /// A name with a tab and a line break is one line of the report and of startup's log, and many copies of one id each name at most three
    /// of the others.
    /// </summary>
    [Fact]
    public void TheReport_StaysOneLineEach_AndShort()
    {
        var file = BuffFixture.SpellsFile();
        for (var copy = 0; copy < 5; copy++)
        {
            file["spells"]!.AsArray().Add(JsonNode.Parse("""{"id": 3, "name": "two\tparts\nof it"}"""));
        }

        var content = Content(file, zones: false);
        var output = new StringWriter();
        ServerBootstrap.ValidateContent(content, output);
        var log = new FakeLogger();
        ServerBootstrap.ReportSpells(ServerBootstrap.BuildRules(content), log);

        Assert.Contains(log.Collector.GetSnapshot(), record => record.Message ==
            "Spell content: spells/spells.json, spells[7].id (spell 3 'two\\tparts\\nof it'): is 3, as at spells[1], " +
            "spells[8], spells[9] and 2 more; no spell with this id counts until only one has it");

        Assert.Contains(
            "Error\tDuplicate spell id\tspells/spells.json, spells[1].id (spell 3 'bless')\tis 3, as at spells[7], " +
            "spells[8], spells[9] and 2 more; no spell with this id counts until only one has it",
            output.ToString().Split(Environment.NewLine));
        Assert.Contains(
            "Error\tDuplicate spell id\tspells/spells.json, spells[7].id (spell 3 'two\\tparts\\nof it')\tis 3, as at " +
            "spells[1], spells[8], spells[9] and 2 more; no spell with this id counts until only one has it",
            output.ToString().Split(Environment.NewLine));
    }

    /// <summary>An id or name that can't be read isn't made up: the finding names neither.</summary>
    [Fact]
    public void AnUnreadableId_IsNoId_InTheFinding()
    {
        var file = BuffFixture.SpellsFile();
        file["spells"]!.AsArray().Add(JsonNode.Parse("""{"name": 7}"""));

        var rules = Check(Content(file, zones: false),
            [("spells[7]", "has no id"), ("spells[7].name", "is 7; it takes text")], world: 1);

        Assert.All(rules.SpellFindings, finding => Assert.Equal("spells/spells.json, " + finding.Path, finding.Location));
    }

    /// <summary>
    /// What the reader, the rules startup builds, startup's report and --validate tell: the same errors, these and no
    /// others; startup doesn't stop over them. <paramref name="world"/> is how many world errors --validate adds.
    /// </summary>
    private static ServerBootstrap.LoadedRules Check(
        string content, IReadOnlyList<(string Path, string Message)> errors, int world = 0)
    {
        static IEnumerable<(string, string)> Errors(IEnumerable<SpellFinding> findings) => findings
            .Where(finding => finding.Severity == ContentSeverity.Error)
            .Select(finding => (finding.Path, finding.Message))
            .Order();

        var read = ContentLoader.ReadSpells(content);
        var rules = ServerBootstrap.BuildRules(content);
        ServerBootstrap.StopOnBrokenRules(rules);
        var log = new FakeLogger();
        ServerBootstrap.ReportSpells(rules, log);
        Assert.Equal(
            rules.SpellFindings.Select(finding => (finding.Severity == ContentSeverity.Error ? LogLevel.Error : LogLevel.Warning,
                $"Spell content: {finding.Detail}")),
            log.Collector.GetSnapshot().SkipLast(1).Select(record => (record.Level, record.Message)));
        var output = new StringWriter();
        var verified = ServerBootstrap.ValidateContent(content, output);

        Assert.Equal(errors.Order(), Errors(rules.SpellFindings));
        Assert.Equal(read.Findings, rules.SpellFindings.Take(read.Findings.Count));
        Assert.Equal(errors.Count + world, verified);
        var printed = output.ToString().Split(Environment.NewLine);
        Assert.All(rules.SpellFindings, finding => Assert.Contains(
            $"{finding.Severity}\t{finding.Category}\t{finding.Location}\t{finding.Message}", printed));
        var summary = log.Collector.GetSnapshot()[^1];
        if (rules.SpellFindings.Count == 0)
        {
            Assert.Equal(LogLevel.Information, summary.Level);
        }
        else
        {
            Assert.Equal(errors.Count > 0 ? LogLevel.Error : LogLevel.Warning, summary.Level);
            Assert.Contains($"*** Spell content: {errors.Count} error(s), ", summary.Message);
            Assert.Contains("dotnet run --project src/EliteMud.Server -- --validate", summary.Message);
        }

        return rules;
    }

    /// <summary>Bless's effect, as the content writes it.</summary>
    private static string BlessEffect() =>
        BuffFixture.Spell(BuffFixture.SpellsFile(), 3)["effects"]![0]!.ToJsonString(
            new System.Text.Json.JsonSerializerOptions { WriteIndented = true });

    private PlayerState Load(EliteMud.Data.Entities.Character character, TestGame game) => CharacterMapper.ToPlayerState(
        character, 7, _fixture.World, AffectDefinitions.Of(game.Service<SpellRegistry>()), new FakeLogger());

    /// <summary>Sets a value at a path such as "classRestrictions[0].minLevel".</summary>
    private static void Set(JsonObject spell, string path, JsonNode? value)
    {
        JsonNode node = spell;
        var parts = path.Split('.');
        foreach (var part in parts[..^1])
        {
            node = Step(node, part)!;
        }

        var last = parts[^1];
        if (last.EndsWith(']'))
        {
            var name = last[..last.IndexOf('[')];
            node[name]![int.Parse(last[(last.IndexOf('[') + 1)..^1])] = value;
        }
        else
        {
            node[last] = value;
        }
    }

    private static JsonNode? Step(JsonNode node, string part) => part.EndsWith(']')
        ? node[part[..part.IndexOf('[')]]![int.Parse(part[(part.IndexOf('[') + 1)..^1])]
        : node[part];

    /// <summary>
    /// A copy of the content with this spell file, its other folders and the zones beside it linked to the real ones
    /// (no zones if not).
    /// </summary>
    private string Content(JsonObject spells, bool zones = true) => Content(spells.ToJsonString(), zones);

    private string Content(string spells, bool zones = true)
    {
        var root = Directory.CreateTempSubdirectory("elitemud-spellcheck-").FullName;
        _roots.Add(root);
        var content = Directory.CreateDirectory(Path.Combine(root, "content")).FullName;
        foreach (var folder in Directory.GetDirectories(Path.Combine(RealWorld.RepositoryRoot, "content"))
                     .Where(folder => Path.GetFileName(folder) != "spells"))
        {
            Directory.CreateSymbolicLink(Path.Combine(content, Path.GetFileName(folder)), folder);
        }

        Directory.CreateDirectory(Path.Combine(content, "spells"));
        File.WriteAllText(Path.Combine(content, "spells", "spells.json"), spells);
        if (zones)
        {
            Directory.CreateSymbolicLink(Path.Combine(root, "zones"), Path.Combine(RealWorld.RepositoryRoot, "zones"));
        }

        return content;
    }
}

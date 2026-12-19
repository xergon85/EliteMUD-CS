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
/// copy of the real content with its spell files changed, and runs it through the reader, the rules startup builds
/// (with startup's report) and --validate, which must tell the same errors, by place and reason, and no other
/// (<see cref="SpellContent.Check"/>). Since docs/intents/27-individual-spell-files.md each spell is a file of its own,
/// so a place is that file and the field in it.
/// </summary>
public sealed class SpellValidationTests : IDisposable
{
    private const string Unknown = "Sim Sala Bim Bam Bom???";
    private const string Twice = "is written twice; JSON readers disagree on which counts, so neither does";
    private const string Copy = "rules/spells/test-blessing.json";
    private const string Bless = "rules/spells/bless.json";

    private readonly BuffFixture _fixture = new();
    private readonly SpellContent _content = new();

    public void Dispose()
    {
        _fixture.Dispose();
        _content.Dispose();
    }

    // ===== Scenario 1: baseline =====

    /// <summary>The content as it is: all nine spells bind, nothing is found, and verification passes.</summary>
    [Fact]
    public void TheContent_HasNoSpellFinding_AndEverySpellBinds()
    {
        var rules = Check(Content(SpellTree.Shipped()), []);

        Assert.Empty(rules.SpellFindings);
        Assert.Equal([1, 3, 5, 15, 16, 30, 32, 79, 90], rules.SpellRegistry.GetAllSpells().Select(spell => spell.Id.Value));
        Assert.Equal(0, rules.DisabledSpells);
    }

    /// <summary>A known warning alone, a missing minimumPosition, is told and leaves verification at 0.</summary>
    [Fact]
    public void AKnownWarning_Alone_PassesVerification()
    {
        var file = SpellTree.Shipped();
        file.Spell(16).Remove("minimumPosition");

        var rules = Check(Content(file), []);

        var warning = Assert.Single(rules.SpellFindings);
        Assert.Equal(
            (ContentSeverity.Warning, "rules/spells/cure-light.json, minimumPosition",
                "has no valid minimumPosition (''); using Standing."),
            (warning.Severity, At(warning), warning.Message));
        Assert.NotNull(rules.SpellRegistry.Find("cure light"));
    }

    /// <summary>
    /// Armor and bless written as before effects, and cure light as a heal before effects: no finding, all cast.
    /// Written both ways, the adapters' problems keep their own words, at the field in the file.
    /// </summary>
    [Fact]
    public void OldFormats_StillBind_AndKeepTheirDiagnostics()
    {
        var file = SpellTree.Shipped();
        var armor = file.Spell(1);
        armor.Remove("effects");
        armor["mechanics"] = JsonNode.Parse("""{"durationFormula": "return 24", "armorClassBonusFormula": "return -20"}""");
        file.Spell(3).Remove("effects");
        var cure = file.Spell(16);
        cure.Remove("effects");
        cure["mechanics"] = JsonNode.Parse("""{"healingFormula": "return random(1, 8) + 1"}""");

        var rules = Check(Content(file), []);

        Assert.Equal(9, rules.SpellRegistry.GetAllSpells().Count);

        armor["mechanics"]!["healingFormula"] = "return 7";
        Check(Content(file),
        [
            ("rules/spells/armor.json, mechanics.durationFormula",
                "it has a mechanics.healingFormula and a mechanics.durationFormula, two ways to write what it does; keep one")
        ]);
    }

    /// <summary>
    /// Magic missile with a mechanics.healingFormula and no effects is a heal written the old way, which isn't for an
    /// enemy: told at its target. Beside its effect, it is two ways to write what it does.
    /// </summary>
    [Theory]
    [InlineData(false, "targetType", "effects are for targetType Self or SingleAlly for now, not 'SingleEnemy'")]
    [InlineData(true, "mechanics.healingFormula",
        "it has effects and a mechanics.healingFormula, the old way to write a heal; keep one")]
    public void AnOldHeal_OnADamageSpell_IsAnError(bool effects, string path, string why)
    {
        var file = SpellTree.Shipped();
        var missile = file.Spell(32);
        missile["mechanics"]!["healingFormula"] = "return 7";
        if (!effects)
        {
            missile.Remove("effects");
        }

        var rules = Check(Content(file), [($"rules/spells/magic-missile.json, {path}", why)]);

        Assert.Null(rules.SpellRegistry.Find("magic missile"));
    }

    /// <summary>A spell with no effects does nothing, so it is out, whatever its target.</summary>
    [Theory]
    [InlineData(32)]
    [InlineData(16)]
    public void ASpellWithoutEffects_IsAnError(int id)
    {
        var file = SpellTree.Shipped();
        file.Spell(id).Remove("effects");

        var rules = Check(Content(file), [(file.FileOf(id), "it has no effects, so it does nothing")]);

        Assert.Null(rules.SpellRegistry.Find(id.ToString()));
    }

    /// <summary>
    /// A formula of armor or cure light written the old way, broken: --validate names it where it is written,
    /// mechanics.durationFormula or mechanics.healingFormula.
    /// </summary>
    [Theory]
    [InlineData(1, "durationFormula", "rules/spells/armor.json, mechanics.durationFormula (spell 1 'armor')")]
    [InlineData(1, "armorClassBonusFormula", "rules/spells/armor.json, mechanics.armorClassBonusFormula (spell 1 'armor')")]
    [InlineData(16, "healingFormula", "rules/spells/cure-light.json, mechanics.healingFormula (spell 16 'cure light')")]
    public void AnOldFormula_IsToldWhereItIsWritten(int id, string field, string name)
    {
        var file = SpellTree.Shipped();
        var spell = file.Spell(id);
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
    /// Four mistakes in four files, the last in bless moved into a folder: all four, each at its file and field, in one
    /// run. The other spells cast, and bless gives no bonus.
    /// </summary>
    [Fact]
    public async Task FourMistakes_AreAllFound_AndTheirSiblingsStillCast()
    {
        var file = SpellTree.Shipped();
        file.Move(3, "wards/bless.json");
        file.Spell(16)["manaCost"] = new JsonObject();
        var hands = file.Spell(5);
        hands.Remove("school");
        hands["__twice"] = 1;
        var bolt = file.Spell(30)["classRestrictions"]![0]!.AsObject();
        bolt["minLevle"] = bolt["minLevel"]!.DeepClone();
        bolt.Remove("minLevel");
        file.Spell(3)["effects"]![0]!["modifiers"]![1]!["stat"] = "saving_magci";
        file.Rewrite(5, text => text.Replace("\"__twice\":1", "\"school\":\"Evocation\",\"school\":\"Fire\""));

        var content = Content(file);
        var rules = Check(content,
        [
            ("rules/spells/burning-hands.json, school", Twice),
            ("rules/spells/cure-light.json, manaCost", "is an object; it takes a whole number"),
            ("rules/spells/lightning-bolt.json, classRestrictions[0].minLevle", "isn't a field of a class restriction"),
            ("rules/spells/wards/bless.json, effects[0].modifiers[1].stat",
                "effects[0].modifiers[1].stat (apply_affect) is 'saving_magci', which is no stat")
        ]);

        Assert.Equal([1, 15, 32, 79, 90], rules.SpellRegistry.GetAllSpells().Select(spell => spell.Id.Value));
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
        var file = SpellTree.Shipped();
        BuffFixture.CopyOfBless(file, 990, "test blessing", BlessEffect().Replace("\"renewal\"", "\"renewel\""));

        var rules = Check(Content(file),
            [($"{Copy}, effects[0].renewel", "effects[0] (apply_affect) has 'renewel', which apply_affect doesn't take")]);

        Assert.Null(rules.SpellRegistry.Find("990"));
    }

    /// <summary>Renewal left out, in a nested folder, is the default, average: 2 hours left and a fresh 6 renew to 4.</summary>
    [Fact]
    public async Task RenewalLeftOut_IsAverage()
    {
        var file = SpellTree.Shipped();
        BuffFixture.CopyOfBless(file, 990, "test blessing", BlessEffect().Replace("\"renewal\": \"average\",", ""));
        file.Move(990, "wards/divine/test-blessing.json");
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
    [InlineData("manaCots", null, "manaCots", "isn't a field of a spell")]
    [InlineData("mechanics", """{"nte": "a note"}""", "mechanics.nte", "isn't a field of mechanics")]
    public void AnUnknownField_OfASpellOrItsMechanics_IsAnError(string field, string? value, string path, string why)
    {
        var file = SpellTree.Shipped();
        var copy = BuffFixture.CopyOfBless(file, 990, "test blessing", BlessEffect());
        copy[field] = value is null ? 8 : JsonNode.Parse(value);

        var rules = Check(Content(file), [($"{Copy}, {path}", why)]);

        Assert.Null(rules.SpellRegistry.Find("990"));
    }

    // ===== Scenario 4: conflicting IDs =====

    /// <summary>
    /// Two files with bless's id, the copy's path before or after bless's, one of them broken too: both places are
    /// told, and neither bless counts.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void TwoBlesses_AreBothOut_AndBothTold(bool first, bool broken)
    {
        var file = SpellTree.Shipped();
        var again = first ? "rules/spells/a-copy.json" : "rules/spells/z-copy.json";
        var copy = file.Copy(3, again["rules/spells/".Length..], 3, "bless copy");
        if (broken)
        {
            copy["manaCost"] = "8";
        }

        var rules = Check(Content(file),
        [
            ($"{Bless}, id", $"is 3, as at {again}; no spell with this id counts until only one has it"),
            ($"{again}, id", $"is 3, as at {Bless}; no spell with this id counts until only one has it"),
            .. broken ? new[] { ($"{again}, manaCost", "is text; it takes a whole number") } : []
        ]);

        Assert.Null(rules.SpellRegistry.Find("3"));
        Assert.Null(rules.Spells.Get(new SpellId(3)));
        Assert.Equal([1, 5, 15, 16, 30, 32, 79, 90], rules.SpellRegistry.GetAllSpells().Select(spell => spell.Id.Value));
    }

    /// <summary>Two magic missiles, or none: the game starts without it, and the rest cast.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MagicMissile_TwiceOrMissing_StaysOut(bool twice)
    {
        var file = SpellTree.Shipped();
        if (twice)
        {
            file.Copy(32, "missile-copy.json", 32, "missile copy");
        }
        else
        {
            file.Remove(32);
        }

        var content = Content(file);
        const string Missile = "rules/spells/magic-missile.json";
        const string Other = "rules/spells/missile-copy.json";
        var rules = Check(content, twice
            ?
            [
                ($"{Missile}, id", $"is 32, as at {Other}; no spell with this id counts until only one has it"),
                ($"{Other}, id", $"is 32, as at {Missile}; no spell with this id counts until only one has it")
            ]
            : []);

        Assert.DoesNotContain(rules.SpellFindings, finding => finding.Severity == ContentSeverity.Warning);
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
        var good = SpellTree.Shipped();
        BuffFixture.CopyOfBless(good, 990, "test blessing", BlessEffect());
        var broken = SpellTree.Shipped();
        BuffFixture.CopyOfBless(broken, 990, "test blessing", BlessEffect().Replace("\"hitroll\"", "\"hitrol\""));
        var character = BuffFixture.Character(null);
        var learner = new PlayerState(1, "Hero", BuffFixture.Yard, 10, "cleric", "human", sex: 1);
        learner.SetSpell(new SpellId(990), 80);
        learner.SetSpellgainTime(new SpellId(990), gained);
        CharacterMapper.UpdateCharacterFromPlayerState(character, learner);

        var brokenContent = Content(broken);
        Check(brokenContent,
        [
            ($"{Copy}, effects[0].modifiers[0].stat",
                "effects[0].modifiers[0].stat (apply_affect) is 'hitrol', which is no stat")
        ]);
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
        var file = SpellTree.Shipped();
        file.Spell(16)["manaCost"] = new JsonObject();
        var content = Content(file, zones: false);
        var output = new StringWriter();

        var errors = ServerBootstrap.ValidateContent(content, output);

        Assert.Equal(2, errors);
        var lines = output.ToString().Split(Environment.NewLine);
        Assert.Contains(lines, line => line.StartsWith("Error\tNo world content\t"));
        Assert.Contains(
            "Error\tMalformed spell\trules/spells/cure-light.json, manaCost (spell 16 'cure light')\tis an object; it takes a whole number",
            lines);
    }

    /// <summary>
    /// No world, no skill files and a spell with a mistake: --validate reports the missing tree as a warning without
    /// stopping startup or hiding the spell error.
    /// </summary>
    [Fact]
    public void NoZones_NoSkills_AndABadSpell_AreAllTold()
    {
        var file = SpellTree.Shipped();
        file.Spell(16)["manaCost"] = new JsonObject();
        var content = Content(file, zones: false);
        Directory.Delete(Path.Combine(content, "rules", "skills"), recursive: true);

        var output = new StringWriter();
        var errors = ServerBootstrap.ValidateContent(content, output);

        var lines = output.ToString().Split(Environment.NewLine);
        Assert.Contains(lines, line => line.StartsWith("Error\tNo world content\t"));
        Assert.Contains(lines, line => line.StartsWith("Warning\tSkill left out\trules/skills\t")
                                       && line.Contains("isn't there, so the content defines no skill"));
        Assert.Contains("Error\tMalformed spell\trules/spells/cure-light.json, manaCost (spell 16 'cure light')\t" +
                        "is an object; it takes a whole number", lines);
        Assert.Equal(2, errors);
    }

    /// <summary>
    /// A spell file that isn't JSON: the file and where the parser stopped; the other spells are read and the world is
    /// still checked.
    /// </summary>
    [Fact]
    public void AFileThatIsNotJson_IsToldWithItsLine_AndTheRestIsChecked()
    {
        var file = SpellTree.Shipped();
        file.Text("broken.json", "{\n  \"version\": 1,\n  \"id\": 990,\n  \"name\": \"x\", }");
        var content = Content(file);

        var rules = Check(content,
        [
            ("rules/spells/broken.json", "isn't JSON at line 4, column 16: The JSON object contains a trailing comma " +
                                         "at the end which is not supported in this mode. Change the reader options.")
        ]);

        Assert.Equal(SpellFinding.MalformedFile, Assert.Single(rules.SpellFindings).Category);
        Assert.Equal(9, rules.SpellRegistry.GetAllSpells().Count);
        Assert.Equal(1, rules.DisabledSpells);
        var output = new StringWriter();
        ServerBootstrap.ValidateContent(content, output);
        Assert.Contains("Exit leads nowhere", output.ToString());
    }

    // ===== Every level the reader reads =====

    /// <summary>
    /// A spell file as a whole: something other than an object, without its version or of another, an object without
    /// an id, or with a field written twice. Each mistake told once, at its place; the nine spells beside it cast.
    /// </summary>
    [Theory]
    [InlineData("""5""", "", "is 5; it takes an object, one spell")]
    [InlineData("""[]""", "", "is a list; it takes an object, one spell")]
    [InlineData("""{"id": 990, "name": "x"}""", "", "has no version; a spell file is version 1")]
    [InlineData("""{"version": "1", "id": 990, "name": "x"}""", "version", "is text; a spell file is version 1")]
    [InlineData("""{"version": 99, "id": 990, "name": "x"}""", "version", "is 99; a spell file is version 1")]
    [InlineData("""{"version": 2, "id": 990, "spells": []}""", "version", "is 2; a spell file is version 1")]
    [InlineData("""{"version": null, "id": 990}""", "version", "is null; a spell file is version 1")]
    [InlineData("""{"version": 1, "version": 1, "id": 990}""", "version", Twice)]
    [InlineData("""{"version": 1, "slug": "invalid", "status": "active", "name": "nameless"}""", "id", "has no id")]
    [InlineData("""{"version": 1, "id": 990, "slug": "invalid", "status": "active", "name": "twice", "name": "again"}""", "name", Twice)]
    public void TheFile_IsChecked(string text, string path, string why)
    {
        var file = SpellTree.Shipped();
        file.Text("x.json", text);

        var rules = Check(Content(file, zones: false),
            [(path.Length == 0 ? "rules/spells/x.json" : $"rules/spells/x.json, {path}", why)], world: 1);

        Assert.Equal(9, rules.SpellRegistry.GetAllSpells().Count);
        Assert.Equal(1, rules.DisabledSpells);
    }

    /// <summary>
    /// A copy of bless with one value of the wrong type or one entry that isn't what it should be: only that, at its
    /// path; the copy is out and the other spells cast.
    /// </summary>
    [Theory]
    [InlineData("id", "\"990\"", "id", "is text; it takes a whole number")]
    [InlineData("id", "null", "id", "is null; it takes a whole number")]
    [InlineData("name", "5", "name", "is 5; it takes text")]
    [InlineData("description", "[]", "description", "is a list; it takes text")]
    [InlineData("type", "{}", "type", "is an object; it takes text")]
    [InlineData("school", "true", "school", "is true; it takes text")]
    [InlineData("minimumLevel", "\"1\"", "minimumLevel", "is text; it takes a whole number")]
    [InlineData("manaCost", "1.5", "manaCost", "is 1.5; it takes a whole number")]
    [InlineData("castTimeRounds", "null", "castTimeRounds", "is null; it takes a whole number")]
    [InlineData("waitStateRounds", "3000000000", "waitStateRounds", "is 3000000000; it takes a whole number")]
    [InlineData("targetType", "1", "targetType", "is 1; it takes text")]
    [InlineData("minimumPosition", "8", "minimumPosition", "is 8; it takes text")]
    [InlineData("classRestrictions", "{}", "classRestrictions", "is an object; it takes a list of class restrictions")]
    [InlineData("classRestrictions", "[5]", "classRestrictions[0]", "is 5; it takes an object with class, minLevel, maxProficiency and difficulty")]
    [InlineData("classRestrictions[0].class", "1", "classRestrictions[0].class", "is 1; it takes text")]
    [InlineData("classRestrictions[0].minLevel", "\"3\"", "classRestrictions[0].minLevel", "is text; it takes a whole number, or null")]
    [InlineData("classRestrictions[0].maxProficiency", "null", "classRestrictions[0].maxProficiency", "is null; it takes a whole number")]
    [InlineData("classRestrictions[0].difficulty", "[]", "classRestrictions[0].difficulty", "is a list; it takes a whole number")]
    [InlineData("classRestrictions[0].level", "3", "classRestrictions[0].level", "isn't a field of a class restriction")]
    [InlineData("mechanics", "[]", "mechanics", "is a list; it takes an object")]
    [InlineData("mechanics", """{"note": 1}""", "mechanics.note", "is 1; it takes text")]
    [InlineData("mechanics", """{"damageFormula": 2}""", "mechanics.damageFormula", "isn't a field of mechanics")]
    [InlineData("effects", "{}", "effects", "is an object; it takes a list of effects")]
    [InlineData("effects", "\"heal\"", "effects", "is text; it takes a list of effects")]
    public void EachValue_IsChecked(string field, string value, string path, string why)
    {
        var file = SpellTree.Shipped();
        var copy = BuffFixture.CopyOfBless(file, 990, "test blessing", BlessEffect());
        Set(copy, field, JsonNode.Parse(value));

        var rules = Check(Content(file, zones: false), [($"{Copy}, {path}", why)], world: 1);

        Assert.Null(rules.SpellRegistry.Find("990"));
        Assert.Equal(9, rules.SpellRegistry.GetAllSpells().Count);
    }

    /// <summary>
    /// A field written in another case is read, and its error is at the field as written: of a spell, of its
    /// mechanics, of a class restriction, and of a field written twice (its first copy).
    /// </summary>
    [Theory]
    [InlineData("", "manaCost", "\"ManaCost\": {}", "ManaCost", "is an object; it takes a whole number")]
    [InlineData("mechanics", "note", "\"Note\": 5", "mechanics.Note", "is 5; it takes text")]
    [InlineData("classRestrictions[0]", "maxProficiency", "\"MaxProficiency\": \"x\"",
        "classRestrictions[0].MaxProficiency", "is text; it takes a whole number")]
    [InlineData("", "manaCost", "\"ManaCost\": 5, \"manaCost\": 5", "ManaCost", Twice)]
    public void AFieldInAnotherCase_IsToldAsWritten(string inside, string field, string written, string path, string why)
    {
        var file = SpellTree.Shipped();
        var hands = file.Spell(5);
        var owner = inside.Length == 0 ? hands : Step(hands, inside)!.AsObject();
        owner.Remove(field);
        owner["__here"] = 1;
        file.Rewrite(5, text => text.Replace("\"__here\":1", written));
        var content = Content(file);

        var rules = Check(content, [($"rules/spells/burning-hands.json, {path}", why)]);

        Assert.Equal(path, Assert.Single(ContentLoader.ReadSpells(content).Findings).Path);
        Assert.Null(rules.SpellRegistry.Find("burning hands"));
    }

    /// <summary>
    /// A targetType that names no target, of damage (magic missile) or a heal (cure light), is an error
    /// at it, and the spell is out. Names only: "999" would parse as an enum value that isn't one.
    /// </summary>
    [Theory]
    [InlineData(32, "SingleEnmey")]
    [InlineData(32, "999")]
    [InlineData(32, "")]
    [InlineData(16, "SingleEnmey")]
    [InlineData(16, "2")]
    public void ATargetTypeThatIsNone_IsAnError_AtIt(int id, string target)
    {
        var file = SpellTree.Shipped();
        file.Spell(id)["targetType"] = target;

        var rules = Check(Content(file),
        [
            ($"{file.FileOf(id)}, targetType",
                $"is '{target}'; it takes one of Self, SingleEnemy, SingleAlly, AreaEnemy, AreaAlly, Room")
        ]);

        Assert.Null(rules.SpellRegistry.Find(id.ToString()));
        Assert.Equal(8, rules.SpellRegistry.GetAllSpells().Count);
    }

    /// <summary>Every target a damage spell can't take, missing and null included, on each of them.</summary>
    public static TheoryData<int, string?> WrongTargets()
    {
        var data = new TheoryData<int, string?>();
        foreach (var id in new[] { 5, 30, 32, 79, 90 })
        {
            foreach (var written in new[] { null, "null", "Self", "SingleAlly", "AreaEnemy", "AreaAlly", "Room" })
            {
                data.Add(id, written);
            }
        }

        return data;
    }

    /// <summary>
    /// A damage spell is cast at an enemy: a targetType missing, null or another one leaves it out, an
    /// error at its targetType saying what it is and what the spell takes; the other eight cast.
    /// </summary>
    [Theory]
    [MemberData(nameof(WrongTargets))]
    public void ADamageSpell_TakesOnlyItsTarget(int id, string? written)
    {
        var file = SpellTree.Shipped();
        var entry = file.Spell(id);
        entry.Remove("targetType");
        if (written is not null)
        {
            entry["targetType"] = written == "null" ? null : written;
        }

        var given = written switch { null => "is missing", "null" => "is null", _ => $"is '{written}'" };
        var rules = Check(Content(file),
            [($"{file.FileOf(id)}, targetType", $"{given}; damage is for targetType SingleEnemy")]);

        Assert.Null(rules.SpellRegistry.Find(id.ToString()));
        Assert.Equal(8, rules.SpellRegistry.GetAllSpells().Count);
        Assert.Equal(1, rules.DisabledSpells);
    }

    /// <summary>The target as written, in another case: told there; and singleenemy, in another case, is SingleEnemy.</summary>
    [Fact]
    public void ASpellsTarget_IsToldAsWritten_AndReadWithoutRegardToCase()
    {
        var file = SpellTree.Shipped();
        var missile = file.Spell(32);
        missile.Remove("targetType");
        missile["TargetType"] = "Self";
        file.Spell(30)["targetType"] = "singleenemy";

        var rules = Check(Content(file),
            [("rules/spells/magic-missile.json, TargetType", "is 'Self'; damage is for targetType SingleEnemy")]);

        Assert.NotNull(rules.SpellRegistry.Find("lightning bolt"));
    }

    /// <summary>
    /// What binding an effect spell finds is told at the field as written too: TargetType that effects can't be used
    /// at, and Effects with two.
    /// </summary>
    [Theory]
    [InlineData("TargetType", "\"SingleEnemy\"", "effects are for targetType SingleAlly for now, not 'SingleEnemy'")]
    [InlineData("Effects", "[{\"kind\": \"heal\", \"amount\": 1}, {\"kind\": \"heal\", \"amount\": 2}]",
        "a spell has one effect for now, and this one has 2")]
    public void WhatBindingFinds_IsToldAsWritten(string field, string value, string why)
    {
        var file = SpellTree.Shipped();
        var cure = file.Spell(16);
        cure.Remove(field.ToLowerInvariant()[..1] + field[1..]);
        cure[field] = JsonNode.Parse(value);

        Check(Content(file), [($"rules/spells/cure-light.json, {field}", why)]);
    }

    /// <summary>
    /// Magic missile written for the caster: neither setspell nor cast, by number or name, at a guard or none, has it.
    /// No mana, no wait, no gain, no fight, and the player stays.
    /// </summary>
    [Fact]
    public async Task ASpellWithTheWrongTarget_CantBeGrantedOrCast()
    {
        var file = SpellTree.Shipped();
        file.Spell(32)["targetType"] = "Self";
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
        var file = SpellTree.Shipped();
        file.Spell(32)["targetType"] = "SingleEnmey";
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
    /// Names written in another case all the way down, Version, Effects, MinimumPosition, ClassRestrictions and Class:
    /// each finding's path is as written, and Version is the version.
    /// </summary>
    [Fact]
    public void PathsInAnotherCase_AreToldAsWritten_AllTheWayDown()
    {
        var file = SpellTree.Shipped();
        static void Rename(JsonObject owner, string from, string to)
        {
            var value = owner[from];
            owner.Remove(from);
            owner[to] = value;
        }

        var bless = file.Spell(3);
        bless["effects"]![0]!["modifiers"]![0]!["stat"] = "hitrol";
        Rename(bless, "effects", "Effects");
        var cure = file.Spell(16);
        cure.Remove("minimumPosition");
        cure["MinimumPosition"] = "Figthing";
        var armor = file.Spell(1);
        var again = armor["classRestrictions"]![0]!.DeepClone().AsObject();
        Rename(again, "class", "Class");
        armor["classRestrictions"]!.AsArray().Add(again);
        Rename(armor, "classRestrictions", "ClassRestrictions");
        Rename(file.Spell(15), "version", "Version");
        var last = armor["ClassRestrictions"]!.AsArray().Count - 1;

        var rules = Check(Content(file),
        [
            ($"rules/spells/armor.json, ClassRestrictions[{last}].Class", "is 'magic-user', already restricted at ClassRestrictions[0]"),
            ($"{Bless}, Effects[0].modifiers[0].stat", "Effects[0].modifiers[0].stat (apply_affect) is 'hitrol', which is no stat")
        ]);

        Assert.Equal(("rules/spells/cure-light.json, MinimumPosition", "has no valid minimumPosition ('Figthing'); using Standing."),
            Assert.Single(rules.SpellFindings, finding => finding.Severity == ContentSeverity.Warning) is var warning
                ? (At(warning), warning.Message)
                : default);
        Assert.NotNull(rules.SpellRegistry.Find("cure critic"));
    }

    /// <summary>
    /// Text JSON allows but no string can hold, an escaped lone surrogate, as a value or a field's name: an error at it,
    /// and the file is out.
    /// </summary>
    [Theory]
    [InlineData("""{"version": 1, "id": 990, "slug": "invalid", "status": "active", "name": "\uD800"}""", "name", false)]
    [InlineData("""{"version": 1, "id": 990, "slug": "invalid", "status": "active", "name": "bad", "\uD800": 1}""", "", true)]
    [InlineData("""{"version": 1, "id": 990, "slug": "invalid", "status": "active", "name": "bad", "effects": [{"kind": "heal", "amount": "\uD800"}]}""", "effects[0].amount", false)]
    [InlineData("""{"version": 1, "id": 990, "slug": "invalid", "status": "active", "name": "bad", "effects": [{"kind": "heal", "\uD800": 1}]}""", "effects[0]", false)]
    public void TextThatIsNotUnicode_IsAnError_AtIt(string text, string path, bool name)
    {
        var file = SpellTree.Shipped();
        file.Text("x.json", text);
        var at = path.Length == 0 ? "rules/spells/x.json" : $"rules/spells/x.json, {path}";

        var rules = Check(Content(file, zones: false),
        [
            (at, name
                ? "has a field name that isn't valid Unicode, such as a lone \\uD800"
                : "is text that isn't valid Unicode, such as a lone \\uD800")
        ], world: 1);

        Assert.Equal(9, rules.SpellRegistry.GetAllSpells().Count);
        Assert.Equal(990, Assert.Single(rules.SpellFindings, finding => At(finding) == at).Id);
    }

    /// <summary>
    /// A spell file that can't be read, or whose UTF-8 isn't valid, is an error at the file or at that text, and the
    /// rest is read and checked.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFileThatCantBeRead_IsAnError(bool locked)
    {
        if (locked && (OperatingSystem.IsWindows() || Environment.UserName == "root"))
        {
            return; // permissions don't keep root or Windows out
        }

        var file = SpellTree.Shipped();
        file.Text("x.json", "{}");
        var content = Content(file, zones: false);
        var path = Path.Combine(content, "rules", "spells", "x.json");
        if (locked)
        {
            File.SetUnixFileMode(path, UnixFileMode.None);
        }
        else
        {
            File.WriteAllBytes(path,
                [.. "{\"version\": 1, \"id\": 990, \"slug\": \"invalid\", \"status\": \"active\", \"name\": \"bad\", \"description\": \""u8, 0xC3, 0x28, .. "\"}"u8]);
        }

        var read = ContentLoader.ReadSpells(content);
        var finding = Assert.Single(read.Findings);
        Assert.Equal(
            (locked ? SpellFinding.MalformedFile : SpellFinding.MalformedSpell, "rules/spells/x.json", locked ? "" : "description"),
            (finding.Category, finding.File, finding.Path));
        Assert.StartsWith(locked ? "can't be read: " : "is text that isn't valid Unicode", finding.Message);
        Assert.Equal(9, read.Spells.Count);
        Assert.Equal(2, ServerBootstrap.ValidateContent(content, new StringWriter()));
    }

    /// <summary>
    /// A class restricted twice in one spell is an error at the second, as a field written twice: entry order would
    /// otherwise pick its maxProficiency. The spell is left out; the rest still cast.
    /// </summary>
    [Fact]
    public void AClassRestrictedTwice_IsAnError_AndTheSpellIsOut()
    {
        var file = SpellTree.Shipped();
        file.Spell(3)["classRestrictions"]!.AsArray().Add(JsonNode.Parse(
            """{"class": "cleric", "minLevel": 3, "maxProficiency": 10, "difficulty": 6}"""));

        var rules = Check(Content(file),
            [($"{Bless}, classRestrictions[3].class", "is 'cleric', already restricted at classRestrictions[0]")]);

        Assert.Null(rules.SpellRegistry.Find("bless"));
        Assert.Equal(8, rules.SpellRegistry.GetAllSpells().Count);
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
        var file = SpellTree.Shipped();
        var restriction = file.Spell(3)["classRestrictions"]![1]!.AsObject();
        restriction.Remove("class");
        if (written is not null)
        {
            restriction["class"] = JsonNode.Parse(written);
        }

        var rules = Check(Content(file), [($"{Bless}, classRestrictions[1].class", why)]);

        Assert.Null(rules.SpellRegistry.Find("bless"));
        Assert.Equal(8, rules.SpellRegistry.GetAllSpells().Count);
    }

    /// <summary>
    /// Classes are looked up as written, so "Cleric" beside "cleric" is no repeat but a class that doesn't exist: the
    /// existing class check refuses it, as one error in --validate and at startup.
    /// </summary>
    [Fact]
    public void AClassRestrictedTwice_InAnotherCase_IsAClassThatDoesNotExist()
    {
        var file = SpellTree.Shipped();
        file.Spell(3)["classRestrictions"]!.AsArray().Add(JsonNode.Parse(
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
        var file = SpellTree.Shipped();
        var copy = file.Spell(3).DeepClone().AsObject();
        copy.Remove("id");
        copy["Id"] = 3;
        copy["name"] = "bless copy";
        copy["slug"] = "bless-copy";
        file.Add("copies/bless.json", copy);
        const string Again = "rules/spells/copies/bless.json";

        Check(Content(file),
        [
            ($"{Bless}, id", $"is 3, as at {Again}; no spell with this id counts until only one has it"),
            ($"{Again}, Id", $"is 3, as at {Bless}; no spell with this id counts until only one has it")
        ]);
    }

    /// <summary>
    /// A file with text that isn't Unicode, or with its id written twice alike, still claims it: it and bless are both
    /// out.
    /// </summary>
    [Theory]
    [InlineData("""{"version": 1, "Id": 3, "slug": "bad", "status": "active", "name": "\uD800"}""", "name", "is text that isn't valid Unicode, such as a lone \\uD800", "Id")]
    [InlineData("""{"version": 1, "id": 3, "Id": 3, "slug": "bad", "status": "active", "name": "bad"}""", "id", Twice, "id")]
    public void ABrokenEntry_StillClaimsItsId(string text, string path, string why, string written)
    {
        var file = SpellTree.Shipped();
        file.Text("x.json", text);
        const string Broken = "rules/spells/x.json";

        var rules = Check(Content(file, zones: false),
        [
            ($"{Broken}, {path}", why),
            ($"{Bless}, id", $"is 3, as at {Broken}; no spell with this id counts until only one has it"),
            ($"{Broken}, {written}", $"is 3, as at {Bless}; no spell with this id counts until only one has it")
        ], world: 1);

        Assert.Null(rules.SpellRegistry.Find("bless"));
    }

    /// <summary>
    /// A name with a tab and a line break is one line of the report and of startup's log, and many copies of one id
    /// each name at most three of the others.
    /// </summary>
    [Fact]
    public void TheReport_StaysOneLineEach_AndShort()
    {
        var file = SpellTree.Shipped();
        for (var copy = 0; copy < 5; copy++)
        {
            file.Add($"copy-{copy}.json", JsonNode.Parse($$"""{"version": 1, "id": 3, "slug": "copy-{{copy}}", "status": "active", "name": "two\tparts\nof it"}""")!.AsObject());
        }

        var content = Content(file, zones: false);
        var output = new StringWriter();
        ServerBootstrap.ValidateContent(content, output);
        var log = new FakeLogger();
        ServerBootstrap.ReportSpells(ServerBootstrap.BuildRules(content), log);

        Assert.Contains(log.Collector.GetSnapshot(), record => record.Message ==
            "Spell content: rules/spells/copy-0.json, id (spell 3 'two\\tparts\\nof it'): is 3, as at " +
            "rules/spells/bless.json, rules/spells/copy-1.json, rules/spells/copy-2.json and 2 more; no spell with this " +
            "id counts until only one has it");

        Assert.Contains(
            "Error\tDuplicate spell id\trules/spells/bless.json, id (spell 3 'bless')\tis 3, as at " +
            "rules/spells/copy-0.json, rules/spells/copy-1.json, rules/spells/copy-2.json and 2 more; no spell with this " +
            "id counts until only one has it",
            output.ToString().Split(Environment.NewLine));
    }

    /// <summary>An id or name that can't be read isn't made up: the finding names neither.</summary>
    [Fact]
    public void AnUnreadableId_IsNoId_InTheFinding()
    {
        var file = SpellTree.Shipped();
        file.Add("x.json", JsonNode.Parse("""{"version": 1, "slug": "bad", "status": "active", "name": 7}""")!.AsObject());

        var rules = Check(Content(file, zones: false),
            [("rules/spells/x.json, id", "has no id"), ("rules/spells/x.json, name", "is 7; it takes text")], world: 1);

        Assert.All(rules.SpellFindings, finding => Assert.Equal(At(finding), finding.Location));
    }

    private static string At(SpellFinding finding) => SpellContent.At(finding);

    private static ServerBootstrap.LoadedRules Check(
        string content, IReadOnlyList<(string At, string Message)> errors, int world = 0) =>
        SpellContent.Check(content, errors, world);

    private string Content(SpellTree spells, bool zones = true) => _content.Folder(spells, zones);

    /// <summary>Bless's effect, as the content writes it.</summary>
    private static string BlessEffect() =>
        SpellTree.Shipped().Spell(3)["effects"]![0]!.ToJsonString(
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
}

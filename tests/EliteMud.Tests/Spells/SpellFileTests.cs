using System.Text.Json.Nodes;
using EliteMud.Application.Affects;
using EliteMud.Application.Session;
using EliteMud.Application.Spells;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Application.World.Validation;
using EliteMud.Data.Entities;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;
using Microsoft.Extensions.Logging.Testing;

namespace EliteMud.Tests.Spells;

/// <summary>
/// docs/intents/27-individual-spell-files.md: each spell is a file of its own under rules/spells, in any folder. A
/// builder copies, moves and fixes one without touching the others, and a spell is its id, wherever its file is.
/// </summary>
public sealed class SpellFileTests : IDisposable
{
    private const string Unknown = "Sim Sala Bim Bam Bom???";
    private const string Twice = "is written twice; JSON readers disagree on which counts, so neither does";
    private const string Bundle = "spells/spells.json";
    private const string Moved =
        "is no longer read: each spell is a file of its own under rules/spells/ now (docs/content-schema.md, Spells)";

    private readonly BuffFixture _fixture = new();
    private readonly SpellContent _content = new();
    private readonly EffectiveStats _stats = new(RulesContent.Empty);

    public void Dispose()
    {
        _fixture.Dispose();
        _content.Dispose();
    }

    // ===== Scenario 1: seven spells survive the split =====

    /// <summary>
    /// The seven shipped spells, one file each, named after the spell, at version 1, read with no finding, each from
    /// its own file. That each is the bundle's entry as it was at f497822, field for field, was checked once when they
    /// were split (docs/intents/27-individual-spell-files.md).
    /// </summary>
    [Fact]
    public void TheShippedSpells_AreOneFileEach_AtVersion1()
    {
        var shipped = SpellTree.Shipped();

        Assert.All(shipped.Spells, spell =>
        {
            Assert.Equal(1, (int)spell.Value["version"]!);
            Assert.Equal($"{((string)spell.Value["name"]!).Replace(' ', '-')}.json", spell.Key);
        });
        var read = ContentLoader.ReadSpells(Path.Combine(RealWorld.RepositoryRoot, "content"));
        Assert.Empty(read.Findings);
        Assert.Equal([1, 3, 5, 15, 16, 30, 32], read.Spells.Keys.Order());
        Assert.All(read.Spells.Values, spell => Assert.Equal(
            new ContentSource(shipped.FileOf(spell.Id)), spell.Source));
    }

    /// <summary>
    /// "cure" is cure critic, the lower number, whichever file comes first: file order is for findings only.
    /// </summary>
    [Fact]
    public void APrefix_FindsTheLowestNumber_WhateverTheFileOrder()
    {
        var spells = SpellTree.Shipped();
        spells.Move(15, "z/cure-critic.json");

        var rules = SpellContent.Check(_content.Folder(spells), []);

        Assert.Equal(15, rules.SpellRegistry.Find("cure")!.Id.Value);
        Assert.Equal(16, rules.SpellRegistry.Find("cure l")!.Id.Value);
    }

    // ===== Scenario 2: move a learned buff =====

    /// <summary>
    /// Bless learned at 80%, cast, a tick, saved; its file moved to wards/divine/favor.json and the game started again:
    /// restored before any cast with its gain time, proficiency, hours left and both bonuses, and it wears off when
    /// it would have.
    /// </summary>
    [Fact]
    public async Task ALearnedBuff_SurvivesItsFileMoving()
    {
        var gained = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
        var spells = SpellTree.Shipped();
        var game = _fixture.Game(_fixture.Spells(spells));
        var learner = new PlayerState(1, "Hero", BuffFixture.Yard, 10, "cleric", "human", sex: 1)
        {
            MaxHitPoints = 100, HitPoints = 100, Mana = 100, MaxMana = 100
        };
        learner.SetSpell(new SpellId(3), 80);
        learner.SetSpellgainTime(new SpellId(3), gained);
        var hero = _fixture.Join(game, learner);
        await game.Type(hero, "cast 'bless'");
        game.Regenerate();
        var player = hero.Context.Player;
        var (proficiency, gainTime) = (player.GetSpell(new SpellId(3)), player.GetAllSpellgainTimes()[new SpellId(3)]);
        var hours = Assert.Single(player.Affects).DurationHours;
        Assert.Equal(5, hours);
        var character = BuffFixture.Character(null);
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        game.Leave(hero);

        spells.Move(3, "wards/divine/favor.json");
        var content = _content.Folder(spells);
        SpellContent.Check(content, []);
        var moved = _fixture.Game(ContentLoader.LoadSpells(content).ToDictionary());
        var back = _fixture.Join(moved, Restore(character, moved));
        var restored = back.Context.Player;

        Assert.Equal((proficiency, gainTime), (restored.GetSpell(new SpellId(3)), restored.GetAllSpellgainTimes()[new SpellId(3)]));
        Assert.Equal((hours, TestAffects.BlessSource), (Assert.Single(restored.Affects).DurationHours, restored.Affects[0].Source));
        Assert.Equal((2, 5), (_stats.Breakdown<Hitroll>(restored).Affects, _stats.Breakdown<SavingMagic>(restored).Affects));
        Assert.Empty(back.Lines());
        for (var tick = 0; tick < hours; tick++)
        {
            moved.Regenerate();
        }

        Assert.Single(restored.Affects);
        moved.Regenerate();
        Assert.Empty(restored.Affects);
        Assert.Equal(["You feel less righteous."], back.Lines());
    }

    /// <summary>
    /// A copy of bless with a fresh id and name, deeper down: granted and cast by name and by number, with nothing
    /// written but its file.
    /// </summary>
    [Fact]
    public async Task ACopyInADeeperFolder_IsGrantedAndCast_ByNameAndNumber()
    {
        var spells = SpellTree.Shipped();
        spells.Copy(3, "wards/divine/lesser/minor-favor.json", 991, "minor favor");
        var content = _content.Folder(spells);
        SpellContent.Check(content, []);
        var game = _fixture.Game(ContentLoader.LoadSpells(content).ToDictionary(), admin: true);
        var immortal = _fixture.Player(game, "Immortal", 10);
        var friend = _fixture.Player(game, "Friend");

        await game.Type(immortal, "setspell 'minor favor' 90");
        await game.Type(immortal, "cast 'minor favor'");
        immortal.Context.Player.WaitState = 0;
        await game.Type(immortal, "cast 991 friend");

        Assert.Equal(["You set your 'minor favor' spell to 90%.", "You feel righteous.", "You cast minor favor on Friend."],
            immortal.Lines());
        Assert.Contains("You feel righteous.", friend.Lines());
        Assert.All(new[] { immortal, friend }, player => Assert.Equal(AffectSource.Spell(new SpellId(991)),
            Assert.Single(player.Context.Player.Affects).Source));
    }

    // ===== Scenario 4: no winner across files =====

    /// <summary>
    /// A copy of bless, or of magic missile, with its id, under the same name in another folder, before or after the
    /// original and broken or not: both places are told, neither counts, and the others cast. Removed, the original
    /// comes back with what a character knew of it.
    /// </summary>
    [Theory]
    [InlineData(3, false, false)]
    [InlineData(3, true, false)]
    [InlineData(3, false, true)]
    [InlineData(32, false, false)]
    [InlineData(32, true, true)]
    public async Task ACopyWithTheSameId_InAnotherFolder_LeavesBothOut(int id, bool reversed, bool broken)
    {
        var gained = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
        var spells = SpellTree.Shipped();
        var name = Path.GetFileName(spells.FileOf(id));
        if (reversed)
        {
            spells.Move(id, $"wards/{name}");
        }

        var original = spells.FileOf(id);
        var copy = spells.Copy(id, reversed ? name : $"wards/{name}", id, $"{spells.Spell(id)["name"]} copy");
        var again = reversed ? $"rules/spells/{name}" : $"rules/spells/wards/{name}";
        if (broken)
        {
            copy["manaCost"] = "8";
        }

        var content = _content.Folder(spells);
        var rules = SpellContent.Check(content,
        [
            ($"{original}, id", $"is {id}, as at {again}; no spell with this id counts until only one has it"),
            ($"{again}, id", $"is {id}, as at {original}; no spell with this id counts until only one has it"),
            .. broken ? new[] { ($"{again}, manaCost", "is text; it takes a whole number") } : []
        ]);

        Assert.Null(rules.Spells.Get(new SpellId(id)));
        Assert.Equal(new[] { 1, 3, 5, 15, 16, 30, 32 }.Where(other => other != id),
            rules.SpellRegistry.GetAllSpells().Select(spell => spell.Id.Value));
        var character = BuffFixture.Character(null);
        var learner = new PlayerState(1, "Hero", BuffFixture.Yard, 10, "cleric", "human", sex: 1);
        learner.SetSpell(new SpellId(id), 80);
        learner.SetSpellgainTime(new SpellId(id), gained);
        learner.SetSpell(new SpellId(1), 100);
        CharacterMapper.UpdateCharacterFromPlayerState(character, learner);
        var game = _fixture.Game(ContentLoader.LoadSpells(content).ToDictionary());
        var hero = _fixture.Join(game, Restore(character, game));
        await game.Type(hero, $"cast {id}");
        hero.Context.Player.WaitState = 0;
        await game.Type(hero, "cast 'armor'");
        Assert.Equal(Unknown, hero.Lines()[0]);
        Assert.Equal([TestAffects.ArmorSource], hero.Context.Player.Affects.Select(affect => affect.Source));
        game.Leave(hero);
        CharacterMapper.UpdateCharacterFromPlayerState(character, hero.Context.Player);

        spells.Remove(again["rules/spells/".Length..]);
        var repaired = _content.Folder(spells);
        var fixedRules = SpellContent.Check(repaired, []);
        var back = Restore(character, _fixture.Game(ContentLoader.LoadSpells(repaired).ToDictionary()));
        Assert.Equal((80, gained), (back.GetSpell(new SpellId(id)), back.GetAllSpellgainTimes()[new SpellId(id)]));
        Assert.NotNull(fixedRules.SpellRegistry.Find(id.ToString()));
    }

    // ===== Scenario 5: a typo that would otherwise default, beside broken siblings =====

    /// <summary>
    /// renewel in bless, nested, and beside it files that aren't JSON, write a field twice, are a list, have no
    /// version, "1" or 99: each told at its file, in one run, each file out on its own, and the other spells cast.
    /// Each finding is logged once, and no broken file gives a spell.
    /// </summary>
    [Fact]
    public async Task EveryBrokenFile_IsToldInOneRun_AndTheOthersCast()
    {
        var spells = SpellTree.Shipped();
        spells.Move(3, "wards/divine/bless.json");
        spells.Rewrite(3, text => text.Replace("\"renewal\"", "\"renewel\""));
        spells.Text("broken/not-json.json", "{\n  \"version\": 1,\n  \"id\": 901,\n  \"name\": \"comma\",\n}");
        spells.Text("broken/twice.json", """{"version": 1, "id": 902, "name": "twice", "manaCost": 5, "manaCost": 6}""");
        spells.Text("broken/list.json", """[{"version": 1, "id": 903, "name": "listed"}]""");
        spells.Text("broken/no-version.json", """{"id": 904, "name": "versionless"}""");
        spells.Text("broken/text-version.json", """{"version": "1", "id": 905, "name": "texted"}""");
        spells.Text("broken/version-99.json", """{"version": 99, "id": 906, "name": "future"}""");
        var content = _content.Folder(spells);

        var rules = SpellContent.Check(content,
        [
            ("rules/spells/broken/list.json", "is a list; it takes an object, one spell"),
            ("rules/spells/broken/no-version.json", "has no version; a spell file is version 1"),
            ("rules/spells/broken/not-json.json", "isn't JSON at line 5, column 1: The JSON object contains a trailing " +
                                                 "comma at the end which is not supported in this mode. Change the reader options."),
            ("rules/spells/broken/text-version.json, version", "is text; a spell file is version 1"),
            ("rules/spells/broken/twice.json, manaCost", Twice),
            ("rules/spells/broken/version-99.json, version", "is 99; a spell file is version 1"),
            ("rules/spells/wards/divine/bless.json, effects[0].renewel",
                "effects[0] (apply_affect) has 'renewel', which apply_affect doesn't take")
        ]);

        Assert.Equal([1, 5, 15, 16, 30, 32], rules.SpellRegistry.GetAllSpells().Select(spell => spell.Id.Value));
        Assert.Equal([1, 3, 5, 15, 16, 30, 32], rules.Spells.GetAll().Select(spell => spell.Id));
        Assert.Equal(7, rules.DisabledSpells);
        Assert.Equal(
            ("rules/spells/broken/twice.json", "manaCost", 902, "twice"),
            Assert.Single(rules.SpellFindings, finding => finding.File == "rules/spells/broken/twice.json") is var twice
                ? (twice.File, twice.Path, twice.Id, twice.Name)
                : default);
        var log = new FakeLogger();
        ServerBootstrap.ReportSpells(rules, log);
        Assert.Equal(rules.SpellFindings.Count + 1, log.Collector.GetSnapshot().Count);
        var game = _fixture.Game(ContentLoader.LoadSpells(content).ToDictionary());
        var hero = _fixture.Player(game, "Hero", 10, 1, 3);
        await game.Type(hero, "cast 'bless'");
        await game.Type(hero, "cast 'armor'");
        Assert.Equal(Unknown, hero.Lines()[0]);
        Assert.Equal([TestAffects.ArmorSource], hero.Context.Player.Affects.Select(affect => affect.Source));
    }

    // ===== Scenario 6: no accidental resurrection =====

    /// <summary>
    /// The old file of every spell alone: one error naming rules/spells, and no other about the spells' files; it is
    /// never read. --validate fails.
    /// </summary>
    [Fact]
    public void TheOldFileAlone_IsOneError_AndNoSpell()
    {
        var content = _content.Folder(null, bundle: OldBundle());

        var rules = SpellContent.Check(content, [(Bundle, Moved)]);

        Assert.Equal(0, rules.Spells.Count);
        Assert.Equal(SpellFinding.OldSpellFile, rules.SpellFindings[0].Category);
        Assert.All(rules.SpellFindings.Skip(1), finding => Assert.Equal(
            (ContentSeverity.Warning, null), (finding.Severity, finding.File)));
    }

    /// <summary>
    /// The old file and the spell files: the old file is an error and never read. With armor's file taken away and
    /// bless's broken, neither comes back from it; the others cast.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BothLayouts_ReadOnlyTheFiles(bool changed)
    {
        var spells = SpellTree.Shipped();
        if (changed)
        {
            spells.Remove(1);
            spells.Spell(3)["manaCost"] = "8";
        }

        var content = _content.Folder(spells, bundle: OldBundle());
        var rules = SpellContent.Check(content,
        [
            (Bundle, Moved),
            .. changed ? new[] { ("rules/spells/bless.json, manaCost", "is text; it takes a whole number") } : []
        ]);

        Assert.Equal(changed ? [5, 15, 16, 30, 32] : [1, 3, 5, 15, 16, 30, 32],
            rules.SpellRegistry.GetAllSpells().Select(spell => spell.Id.Value));
        var game = _fixture.Game(ContentLoader.LoadSpells(content).ToDictionary());
        var hero = _fixture.Player(game, "Hero", 10, 1, 3, 16);
        await game.Type(hero, "cast 'armor'");
        hero.Context.Player.WaitState = 0;
        await game.Type(hero, "cast 'bless'");
        hero.Context.Player.WaitState = 0;
        await game.Type(hero, "cast 'cure light'");
        Assert.Equal(changed ? [Unknown, Unknown] : ["You feel someone protecting you.", "You feel righteous."],
            hero.Lines().Take(2));
    }

    /// <summary>
    /// No spell files, as no folder or an empty one, and no old file: a warning, as a missing spell file always was,
    /// and no spell; --validate passes on warnings alone.
    /// </summary>
    [Theory]
    [InlineData(false, "rules/spells", "isn't there, so the content defines no spell")]
    [InlineData(true, "rules/spells", "has no spell file, so the content defines no spell")]
    public void NoSpellFiles_IsAWarning(bool empty, string at, string why)
    {
        var content = _content.Folder(empty ? new SpellTree() : null);

        var rules = SpellContent.Check(content, []);

        var first = rules.SpellFindings[0];
        Assert.Equal((ContentSeverity.Warning, SpellFinding.LeftOut, at, why),
            (first.Severity, first.Category, SpellContent.At(first), first.Message));
        Assert.Equal(0, rules.Spells.Count);
    }

    /// <summary>The old file and an empty folder: only the old file's error, which says where spells go.</summary>
    [Fact]
    public void TheOldFile_AndAnEmptyFolder_AreOneError()
    {
        var content = _content.Folder(new SpellTree(), bundle: OldBundle());

        var rules = SpellContent.Check(content, [(Bundle, Moved)]);

        Assert.DoesNotContain(rules.SpellFindings, finding => finding.File == "rules/spells");
    }

    /// <summary>A folder of spells that can't be listed, and a link: told at their paths; the other spells are read.</summary>
    [Fact]
    public void WhatDiscoveryCantLookInto_IsAnError_AtItsPath()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // making links needs rights Windows doesn't give by default
        }

        var spells = SpellTree.Shipped();
        var content = _content.Folder(spells);
        Directory.CreateSymbolicLink(Path.Combine(content, "rules", "spells", "loop"), Path.Combine(content, "rules"));

        var rules = SpellContent.Check(content, [("rules/spells/loop", "is a link, which isn't followed")]);

        Assert.Equal(SpellFinding.MalformedFile, Assert.Single(rules.SpellFindings).Category);
        Assert.Equal(7, rules.SpellRegistry.GetAllSpells().Count);
    }

    /// <summary>
    /// The AppleDouble file macOS leaves beside a spell copied to another drive: skipped, so the game and --validate
    /// tell nothing about it.
    /// </summary>
    [Fact]
    public void AMacOsDotUnderscoreFile_IsSkipped()
    {
        var spells = SpellTree.Shipped();
        var content = _content.Folder(spells);
        File.WriteAllBytes(Path.Combine(content, "rules", "spells", "._bless.json"), "\u0000\u0005\u0016\u0007Mac OS X"u8.ToArray());

        var rules = SpellContent.Check(content, []);

        Assert.Empty(rules.SpellFindings);
        Assert.Equal(0, ServerBootstrap.ValidateContent(content, new StringWriter()));
        Assert.Equal(7, rules.SpellRegistry.GetAllSpells().Count);
    }

    /// <summary>
    /// A named pipe called pipe.json beside the spells: told as an error at it, never opened, so startup and --validate
    /// don't wait on it, and the seven spells are read.
    /// </summary>
    [Fact]
    public void ANamedPipe_IsAnError_AndDoesntHoldUpTheCheck()
    {
        var content = _content.Folder(SpellTree.Shipped());
        var pipe = Path.Combine(content, "rules", "spells", "pipe.json");
        if (!ContentDiscoveryTests.TryMakePipe(pipe))
        {
            return; // no named pipes here
        }

        var checking = Task.Run(() => SpellContent.Check(content, [("rules/spells/pipe.json", "isn't a regular file")]));
        if (!checking.Wait(TimeSpan.FromSeconds(60)))
        {
            ContentDiscoveryTests.ReleasePipe(pipe);
            Assert.Fail("the check is still waiting on the pipe");
        }

        var rules = checking.Result;
        Assert.Equal(SpellFinding.MalformedFile, Assert.Single(rules.SpellFindings).Category);
        Assert.Equal([1, 3, 5, 15, 16, 30, 32], rules.SpellRegistry.GetAllSpells().Select(spell => spell.Id.Value).Order());
    }

    /// <summary>
    /// A broken formula in a spell whose file was renamed and moved, written in code (magic missile) or as an effect
    /// (cure light): startup refuses it, and --validate tells it, at the file and the field as written, not by the
    /// spell's name alone.
    /// </summary>
    [Theory]
    [InlineData(32, "magic missile", "mechanics.damageFormula")]
    [InlineData(16, "cure light", "effects[0].amount")]
    public void ABrokenFormula_IsToldAtItsFileAndField(int id, string name, string field)
    {
        var spells = SpellTree.Shipped();
        spells.Move(id, "wards/divine/favor.json");
        var spell = spells.Spell(id);
        if (field.StartsWith("mechanics", StringComparison.Ordinal))
        {
            spell["mechanics"]!["damageFormula"] = "return lvel";
        }
        else
        {
            spell["effects"]![0]!["amount"] = "return lvel";
        }

        var content = _content.Folder(spells);
        var at = $"formula rules/spells/wards/divine/favor.json, {field} (spell {id} '{name}') (\"return lvel\")";

        var stopped = Assert.Throws<ContentConfigurationException>(
            () => ServerBootstrap.StopOnBrokenRules(ServerBootstrap.BuildRules(content)));
        Assert.Contains($"\n  {at} reads unknown variable(s) 'lvel'", stopped.Message);
        var output = new StringWriter();
        Assert.Equal(1, ServerBootstrap.ValidateContent(content, output));
        Assert.Contains(output.ToString().Split(Environment.NewLine),
            line => line.StartsWith($"Error\tBroken formula\t{at} reads unknown variable(s) 'lvel'", StringComparison.Ordinal));
    }

    /// <summary>The bundle as it was before the split: the shipped spells in one file, at version 2.</summary>
    private static string OldBundle() => new JsonObject
    {
        ["version"] = 2,
        ["description"] = "Spell metadata for EliteMUD",
        ["spells"] = new JsonArray(SpellTree.Shipped().Spells.Values.Select(spell =>
        {
            var entry = spell.DeepClone().AsObject();
            entry.Remove("version");
            return (JsonNode)entry;
        }).ToArray())
    }.ToJsonString();

    private PlayerState Restore(Character character, TestGame game) => CharacterMapper.ToPlayerState(
        character, 7, _fixture.World, AffectDefinitions.Of(game.Service<SpellRegistry>()), new FakeLogger());
}

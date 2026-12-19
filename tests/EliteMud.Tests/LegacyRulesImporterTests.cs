using System.Diagnostics;
using EliteMud.Application.Skills;
using EliteMud.Cli;
using ImportCommand = EliteMud.Cli.Program;
using EliteMud.Game;
using EliteMud.Tests.Skills;
using System.Text.Json;
using EliteMud.Legacy.Import;
using EliteMud.Server;
using EliteMud.Tests.Server;

namespace EliteMud.Tests;

/// <summary>
/// Runs "elitemud-import rules" on a cut-down legacy source (Fixtures/LegacyRules): two classes, an unused class
/// slot, a dual-class, and four races including a short allowed_classes table, as in the real source.
/// </summary>
public sealed class LegacyRulesImporterTests : IDisposable
{
    private static readonly string LegacyRoot = Path.Combine(AppContext.BaseDirectory, "Fixtures", "LegacyRules");

    private static readonly string Shipped = Path.Combine(RealWorld.RepositoryRoot, "content");
    private static AbilityCatalog<SkillId> Catalog => ContentLoader.ReadSkills(Shipped).Catalog;

    private readonly string _content = Path.Combine(Path.GetTempPath(), $"elitemud-rules-import-{Guid.NewGuid():N}");

    public LegacyRulesImporterTests()
    {
        Directory.CreateDirectory(Path.Combine(_content, "meta"));
        File.WriteAllText(Path.Combine(_content, "meta", "legacy-import.json"), """
            {
              "raceAvailability": [
                { "race": "god", "availability": "unused", "note": "not used", "source": "test" },
                { "race": "angel", "availability": "granted", "note": "after an RP quest", "source": "test" },
                { "race": "dwarf", "availability": "granted", "note": "in the menu anyway", "source": "test" },
                { "race": "phoenix", "availability": "granted", "note": "no such race", "source": "test" }
              ]
            }
            """);
    }

    public void Dispose() => Directory.Delete(_content, recursive: true);

    [Fact]
    public async Task Classes_GetCurveProfileStatsAndTitles()
    {
        await ImportAsync();

        var mage = Read("rules/classes/magic-user.json");
        Assert.Equal("Magic-User", mage.GetProperty("name").GetString());
        Assert.Equal("#MMu#N", mage.GetProperty("abbreviation").GetString());
        Assert.Equal(1, mage.GetProperty("legacyNumber").GetInt32());
        Assert.Equal("a", mage.GetProperty("menuKey").GetString()); // 'a' + class number - 1
        Assert.Equal("mage", mage.GetProperty("xpCurve").GetString());
        Assert.Equal("mage", mage.GetProperty("levelUpProfile").GetString());
        Assert.Equal(new[] { "int", "wis" }, Strings(mage.GetProperty("primeStats")));
        Assert.False(mage.GetProperty("strengthBonus").GetBoolean());
        Assert.Equal(4, mage.GetProperty("thac0LevelDivisor").GetInt32());
        Assert.Equal(40, mage.GetProperty("titles").GetArrayLength());
        Assert.Equal("Mage 1ess", mage.GetProperty("titles")[1].GetProperty("female").GetString());

        var warrior = Read("rules/classes/warrior.json");
        Assert.Equal("d", warrior.GetProperty("menuKey").GetString());
        Assert.Equal("warrior", warrior.GetProperty("family").GetString());
        Assert.Equal(1, warrior.GetProperty("version").GetInt32());
        Assert.Equal(2, warrior.GetProperty("startingModifiers").GetProperty("str").GetInt32());
        Assert.Equal(2, warrior.GetProperty("startingModifiers").GetProperty("con").GetInt32());
        Assert.Equal("pick-lock", warrior.GetProperty("startingSkills")[0].GetProperty("skill").GetString());
        Assert.Equal("fighter", warrior.GetProperty("xpCurve").GetString());
        Assert.Equal(new[] { "str", "con" }, Strings(warrior.GetProperty("primeStats")));
        Assert.True(warrior.GetProperty("strengthBonus").GetBoolean());
        Assert.Equal(3, warrior.GetProperty("thac0LevelDivisor").GetInt32());

        // The DO_NOT_USE slot and the dual-class aren't written
        Assert.Equal(
            new[] { "magic-user.json", "warrior.json" },
            Directory.GetFiles(Path.Combine(_content, "rules/classes")).Select(Path.GetFileName).Order());
    }

    [Fact]
    public async Task XpCurve_InterpolatesLegacyRowsLikeExpNeeded()
    {
        await ImportAsync();

        // Mage rows are 1, 1000, 2000, ...: level L uses rows[L/3+1] plus a third of the step per L%3 (integer math)
        var thresholds = Read("progression/xp-curves/mage.json").GetProperty("thresholds");
        Assert.Equal(109, thresholds.GetArrayLength());
        Assert.Equal(1333, thresholds[0].GetInt32());
        Assert.Equal(1666, thresholds[1].GetInt32());
        Assert.Equal(2000, thresholds[2].GetInt32());
        Assert.Equal(37333, thresholds[108].GetInt32());
        Assert.Equal(2666, Read("progression/xp-curves/fighter.json").GetProperty("thresholds")[0].GetInt32());
    }

    [Fact]
    public async Task LevelUpProfile_BecomesFormulas()
    {
        await ImportAsync();

        var fighter = Read("progression/level-up/fighter.json");
        Assert.Equal(new[] { "warrior" }, Strings(fighter.GetProperty("classes")));
        Assert.Equal("return math.max(1, random(1, 5) + div(con, 2))", fighter.GetProperty("hpGain").GetString());
        Assert.Equal("if level == 1 then return 0 end return 5", fighter.GetProperty("manaGain").GetString());
        Assert.Equal("return 3", fighter.GetProperty("moveGain").GetString());
        Assert.StartsWith("limits.c:", fighter.GetProperty("source").GetString());
    }

    [Fact]
    public async Task Races_GetTablesAvailabilityAndAllowedClasses()
    {
        await ImportAsync();

        var human = Read("races/human.json");
        Assert.Equal("creation", human.GetProperty("availability").GetString());
        Assert.Equal(new[] { "magic-user", "warrior" }, Strings(human.GetProperty("allowedClasses")));

        var dwarf = Read("races/dwarf.json");
        Assert.Equal("creation", dwarf.GetProperty("availability").GetString()); // the menu beats the config
        Assert.Equal("b", dwarf.GetProperty("menuKey").GetString()); // the letter in the race menu
        Assert.Equal("#RDwarven#N", dwarf.GetProperty("titleName").GetString());
        Assert.Equal(20, dwarf.GetProperty("statMax").GetProperty("str").GetInt32());
        Assert.Equal(16, dwarf.GetProperty("statMax").GetProperty("int").GetInt32());
        Assert.Equal(55, dwarf.GetProperty("start").GetProperty("hp").GetInt32());
        Assert.Equal(48, dwarf.GetProperty("averages").GetProperty("heightInches").GetInt32());
        Assert.Equal(new[] { "warrior" }, Strings(dwarf.GetProperty("allowedClasses")));

        var god = Read("races/god.json");
        Assert.Equal("unused", god.GetProperty("availability").GetString());
        Assert.Equal("not used", god.GetProperty("availabilityNote").GetString());
        Assert.Equal(JsonValueKind.Null, god.GetProperty("menuKey").ValueKind);

        var angel = Read("races/angel.json");
        Assert.Equal("granted", angel.GetProperty("availability").GetString());
        Assert.Equal(0, angel.GetProperty("allowedClasses").GetArrayLength());
    }

    [Fact]
    public async Task Log_RecordsEverySkipAndFix()
    {
        var log = await ImportAsync();

        AssertLogged(log, LegacyImportSeverity.Warning, "Short race table", "no entry for race 3 (angel)");
        AssertLogged(log, LegacyImportSeverity.Warning, "Race availability", "no race 'phoenix'");
        AssertLogged(log, LegacyImportSeverity.Warning, "Race availability", "dwarf is in the creation menu");
        AssertLogged(log, LegacyImportSeverity.Info, "Class skipped", "dual-class: dual/multi-class");
        AssertLogged(log, LegacyImportSeverity.Info, "Class skipped", "unused class slot (Unused UN)");
        AssertLogged(log, LegacyImportSeverity.Info, "Allowed class skipped", "human: DO_NOT_USE");
        AssertLogged(log, LegacyImportSeverity.Info, "Playable races", "2 races in the creation menu");
        Assert.True(File.Exists(Path.Combine(_content, "meta", "legacy-rules-import-log.txt")));
    }

    [Fact]
    public async Task MissingConfig_IsWarnedAndRacesOutsideTheMenuAreUnknown()
    {
        File.Delete(Path.Combine(_content, "meta", "legacy-import.json"));

        var log = await ImportAsync();

        AssertLogged(log, LegacyImportSeverity.Warning, "Config", "not found");
        Assert.Equal("unknown", Read("races/angel.json").GetProperty("availability").GetString());
    }

    [Fact]
    public async Task OccupiedDestinationRefusesBeforeWriting()
    {
        var edited = Path.Combine(_content, "rules", "rules/classes", "nested", "blue.json");
        Directory.CreateDirectory(Path.GetDirectoryName(edited)!);
        File.WriteAllText(edited, "builder's edits");
        var before = Directory.GetFiles(_content, "*", SearchOption.AllDirectories).Order().ToArray();

        var error = await Assert.ThrowsAsync<IOException>(ImportAsync);

        Assert.Contains(_content, error.Message);
        Assert.Contains("fresh", error.Message);
        Assert.Equal(before, Directory.GetFiles(_content, "*", SearchOption.AllDirectories).Order());
        Assert.Equal("builder's edits", File.ReadAllText(edited));
    }

    [Fact]
    public async Task PreviousImportRefusesBeforeWriting()
    {
        await ImportAsync();
        var before = Directory.GetFiles(_content, "*", SearchOption.AllDirectories)
            .ToDictionary(file => file, File.ReadAllText);

        await Assert.ThrowsAsync<IOException>(ImportAsync);

        Assert.Equal(before.Keys.Order(), Directory.GetFiles(_content, "*", SearchOption.AllDirectories).Order());
        Assert.All(before, pair => Assert.Equal(pair.Value, File.ReadAllText(pair.Key)));
    }

    [Theory]
    [InlineData("ch->abilities.str = 11;", "ch->abilities.str = 12;", 1)]
    [InlineData("ch->abilities.str = 11;", "/* baseline removed */", null)]
    public async Task StartingModifiersAreDifferencesFromTheActualSourceBaseline(string original, string replacement, int? strength)
    {
        using var source = new LegacySourceCopy(LegacyRoot);
        source.Edit("act.wizard.c", text => text.Replace(original, replacement));
        if (strength is null)
        {
            var error = await Assert.ThrowsAsync<InvalidDataException>(() => ImportAsync(source.Root));
            Assert.Contains("missing baseline for str", error.Message);
            Assert.False(Directory.Exists(Path.Combine(_content, "rules")));
            return;
        }

        await ImportAsync(source.Root);
        var modifiers = Read("rules/classes/warrior.json").GetProperty("startingModifiers");
        Assert.Equal(strength, modifiers.GetProperty("str").GetInt32());
        Assert.Equal(2, modifiers.GetProperty("con").GetInt32());
    }

    [Theory]
    [InlineData("stradd=TRUE;", true)]
    [InlineData("/* stradd = TRUE; */", false)]
    public async Task ExceptionalStrengthReadsAssignmentsAndIgnoresComments(string replacement, bool expected)
    {
        using var source = new LegacySourceCopy(LegacyRoot);
        source.Edit("limits.c", text => text.Replace("stradd = TRUE;", replacement));
        await ImportAsync(source.Root);
        Assert.Equal(expected, Read("rules/classes/warrior.json").GetProperty("strengthBonus").GetBoolean());
    }

    [Fact]
    public async Task MissingGrowthCaseFailsBeforeAnyExport()
    {
        using var source = new LegacySourceCopy(LegacyRoot);
        source.Edit("limits.c", text => text[..text.IndexOf("improve_abilities", StringComparison.Ordinal)] +
            text[text.IndexOf("improve_abilities", StringComparison.Ordinal)..].Replace("case CLASS_WARRIOR:", ""));
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => ImportAsync(source.Root));
        Assert.Contains("class warrior is in no improve_abilities() case", error.Message);
        Assert.False(Directory.Exists(Path.Combine(_content, "rules")));
    }

    [Fact]
    public async Task UnknownStartingSkillSymbolAndMissingCanonicalIdentityPreventExport()
    {
        using var source = new LegacySourceCopy(LegacyRoot);
        source.Edit("act.wizard.c", text => text.Replace("SKILL_PICK_LOCK", "SKILL_UNKNOWN"));
        var unknown = await Assert.ThrowsAsync<InvalidDataException>(() => ImportAsync(source.Root));
        Assert.Contains("unknown skill symbol 'SKILL_UNKNOWN'", unknown.Message);
        var missing = await Assert.ThrowsAsync<InvalidDataException>(() => ImportAsync(LegacyRoot, new AbilityCatalog<SkillId>([])));
        Assert.Contains("SKILL_PICK_LOCK (316)", missing.Message);
        Assert.False(Directory.Exists(Path.Combine(_content, "rules")));
    }

    [Fact]
    public async Task CliAndServerReadTheSameNestedSkillIdentitiesAndTheExportUsesTheCatalogSlug()
    {
        using var source = new LegacySourceCopy(LegacyRoot);
        var input = Path.Combine(source.Root, "catalog");
        var fixture = SkillTree.Shipped();
        fixture.Move(316, "old/trade/new-name.json");
        fixture.Skill(316)["slug"] = "test-pick-lock";
        fixture.WriteTo(input);
        var catalogFile = Path.Combine(input, "rules/skills/old/trade/new-name.json");
        var before = File.ReadAllBytes(catalogFile);
        var server = ContentLoader.ReadSkills(input);
        var cli = RulesImportSkillCatalog.Read(input);
        Assert.Equal(server.Catalog.Entries.OrderBy(entry => entry.Id.Value), cli.Entries.OrderBy(entry => entry.Id.Value));

        Assert.Equal(0, await ImportCommand.HandleRules(["rules", source.Root, _content, "--skill-content", input]));
        Assert.Equal(1, await ImportCommand.HandleRules(["rules", source.Root, _content, "--skill-content", input]));
        Assert.Equal("test-pick-lock", Read("rules/classes/warrior.json").GetProperty("startingSkills")[0].GetProperty("skill").GetString());
        Assert.Equal(before, File.ReadAllBytes(catalogFile));
    }

    [Theory]
    [InlineData("id", 316, "other-pick-lock")]
    [InlineData("slug", 599, "pick-lock")]
    public async Task AmbiguousCanonicalSkillIsRejectedAcrossStatuses(string field, int id, string slug)
    {
        using var source = new LegacySourceCopy(LegacyRoot);
        var input = Path.Combine(source.Root, "catalog");
        var fixture = SkillTree.Shipped();
        fixture.Add("nested/duplicate.json", new System.Text.Json.Nodes.JsonObject
        {
            ["version"] = 1, ["id"] = id, ["slug"] = slug, ["name"] = "Duplicate", ["status"] = "planned"
        });
        fixture.WriteTo(input);
        var server = ContentLoader.ReadSkills(input);
        Assert.Null(server.Catalog.SlugOf(new SkillId(316)));
        var cli = Assert.Throws<InvalidDataException>(() => RulesImportSkillCatalog.Read(input));
        Assert.Contains($"Ambiguous skill {field}", cli.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("duplicate.json", cli.Message);
        Assert.Contains("pick-lock.json", cli.Message);
        Assert.Equal(1, await ImportCommand.HandleRules(["rules", source.Root, _content, "--skill-content", input]));
        Assert.False(Directory.Exists(Path.Combine(_content, "rules")));
    }

    [Fact]
    public async Task LinkedDestinationAndExistingLogRemainUntouched()
    {
        using var source = new LegacySourceCopy(LegacyRoot);
        var link = Path.Combine(source.Root, "link");
        Directory.CreateSymbolicLink(link, _content);
        var log = Path.Combine(_content, "meta/legacy-rules-import-log.txt");
        File.WriteAllText(log, "older run");
        var before = Directory.GetFiles(_content, "*", SearchOption.AllDirectories).Order().ToArray();

        await Assert.ThrowsAsync<IOException>(() => new LegacyRulesImporter().ImportAsync(source.Root, link, CancellationToken.None, Catalog).AsTask());
        await Assert.ThrowsAsync<IOException>(() => ImportAsync());
        Assert.Equal(1, await ImportCommand.HandleRules(["rules", source.Root, link, "--skill-content", Shipped]));
        Assert.Equal(1, await ImportCommand.HandleRules(["rules", source.Root, _content, "--skill-content", Shipped]));
        Assert.Equal(before, Directory.GetFiles(_content, "*", SearchOption.AllDirectories).Order());
        Assert.Equal("older run", File.ReadAllText(log));
        Assert.Equal(_content, new DirectoryInfo(link).LinkTarget);
    }

    [Fact]
    public async Task CleanStagesAreRepeatableAndCanBeLoadedWithTheHandWrittenProgressionRule()
    {
        using var source = new LegacySourceCopy(LegacyRoot);
        var second = Path.Combine(source.Root, "another-stage");
        Directory.CreateDirectory(Path.Combine(second, "meta"));
        var config = Path.Combine(_content, "meta/legacy-import.json");
        var originalConfig = File.ReadAllText(config);
        File.Copy(config, Path.Combine(second, "meta/legacy-import.json"));
        await ImportAsync(source.Root);
        await new LegacyRulesImporter().ImportAsync(source.Root, second, CancellationToken.None, Catalog);

        var files = Directory.GetFiles(_content, "*", SearchOption.AllDirectories);
        Assert.Equal(files.Length, Directory.GetFiles(second, "*", SearchOption.AllDirectories).Length);
        Assert.All(files, file => Assert.Equal(File.ReadAllBytes(file), File.ReadAllBytes(Path.Combine(second, Path.GetRelativePath(_content, file)))));
        Assert.Equal(originalConfig, File.ReadAllText(config));

        File.Copy(Path.Combine(Shipped, "progression/rules.json"), Path.Combine(second, "progression/rules.json"));
        var (rules, errors) = RulesContentLoader.Load(second, Catalog);
        Assert.Empty(errors);
        Assert.Equal(4, rules.ClassFamilies.Count);
        Assert.Equal(new StartingSkill(new(316), 10), Assert.Single(rules.Classes["warrior"].StartingSkills));
        Assert.Same(rules.ClassFamilies["warrior"], rules.Classes["warrior"].Family);
    }

    [Theory]
    [InlineData("rules/classes", "warrior.json")]
    [InlineData("rules/class-families", "warrior.json")]
    [InlineData("meta", "legacy-rules-import-log.txt")]
    public void OutputAppearingAfterTheInitialCheckIsNeverTruncated(string folder, string filename)
    {
        var checkedStage = LegacyRulesImporter.CheckStaging(_content);
        Directory.CreateDirectory(Path.Combine(_content, folder));
        var path = Path.Combine(_content, folder, filename);
        File.WriteAllText(path, "a separate writer appeared");

        Assert.Throws<IOException>(() => LegacyRulesImporter.CreateStageOutput(checkedStage, folder, filename));
        Assert.Equal("a separate writer appeared", File.ReadAllText(path));
    }

    [Fact]
    public async Task DestinationWithAnUninspectableParentIsRefusedBeforeSourceRead()
    {
        var parent = Path.Combine(_content, "blocked");
        File.WriteAllText(parent, "file where a directory would be");
        var destination = Path.Combine(parent, "stage");
        var error = await Assert.ThrowsAsync<IOException>(() => new LegacyRulesImporter()
            .ImportAsync("missing-source", destination, CancellationToken.None, Catalog).AsTask());
        Assert.Contains(destination, error.Message);
        Assert.Contains("fresh folder", error.Message);
        Assert.Equal("file where a directory would be", File.ReadAllText(parent));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LinkedStageAncestorIsRefusedEvenWhenTheImmediateParentExists(bool stageAlreadyExists)
    {
        using var source = new LegacySourceCopy(LegacyRoot);
        var game = Path.Combine(source.Root, "content");
        SkillTree.Shipped().WriteTo(game);
        var classes = Directory.CreateDirectory(Path.Combine(game, "rules/classes")).FullName;
        File.WriteAllText(Path.Combine(classes, "edited.json"), "builder's file");
        var review = Path.Combine(classes, "review");
        if (stageAlreadyExists)
            Directory.CreateDirectory(review);
        var alias = Path.Combine(source.Root, "catalog-link");
        Directory.CreateSymbolicLink(alias, game);
        var linkedReview = Path.Combine(alias, "rules/classes/review");
        var before = Snapshot(game);

        var direct = await Assert.ThrowsAsync<IOException>(() => new LegacyRulesImporter()
            .ImportAsync(source.Root, linkedReview, CancellationToken.None, Catalog).AsTask());
        Assert.Contains("catalog-link", direct.Message);
        Assert.Contains("is a link", direct.Message);
        Assert.Equal(1, await ImportCommand.HandleRules(["rules", source.Root, linkedReview, "--skill-content", game]));
        Assert.Equal(before, Snapshot(game));
        Assert.Equal(stageAlreadyExists, Directory.Exists(review));
    }

    [Fact]
    public async Task LinkedCatalogAncestorCannotHideThatTheStageIsInsideTheCatalog()
    {
        using var source = new LegacySourceCopy(LegacyRoot);
        var game = Path.Combine(source.Root, "installation", "content");
        SkillTree.Shipped().WriteTo(game);
        var review = Path.Combine(Directory.CreateDirectory(Path.Combine(game, "rules/classes")).FullName, "review");
        var alias = Path.Combine(source.Root, "installation-link");
        Directory.CreateSymbolicLink(alias, Path.Combine(source.Root, "installation"));
        var before = Snapshot(game);

        Assert.Equal(1, await ImportCommand.HandleRules(["rules", source.Root, review, "--skill-content", Path.Combine(alias, "content")]));
        Assert.Equal(before, Snapshot(game));
        Assert.False(Directory.Exists(review));
    }

    [Fact]
    public async Task MacTempAliasesAreNormalizedBeforeCheckingWhetherTheStageIsInsideTheCatalog()
    {
        if (!OperatingSystem.IsMacOS())
            return;

        using var source = new LegacySourceCopy(LegacyRoot);
        var game = Path.Combine(source.Root, "content");
        SkillTree.Shipped().WriteTo(game);
        var physical = game.StartsWith("/private/", StringComparison.Ordinal) ? game : $"/private{game}";
        var viaSystemLink = physical["/private".Length..];
        var review = Path.Combine(physical, "rules", "review");
        var before = Snapshot(game);

        Assert.Equal(physical, RulesImportPath.Normalize(viaSystemLink));
        Assert.Equal(1, await ImportCommand.HandleRules(["rules", source.Root, review, "--skill-content", viaSystemLink]));
        Assert.Equal(before, Snapshot(game));
        Assert.False(Directory.Exists(review));
    }

    [Fact]
    public async Task CliRejectsANamedPipeInTheCanonicalSkillTreeWithoutOpeningIt()
    {
        using var source = new LegacySourceCopy(LegacyRoot);
        var game = Path.Combine(source.Root, "content");
        SkillTree.Shipped().WriteTo(game);
        var nested = Directory.CreateDirectory(Path.Combine(game, "rules/skills/nested")).FullName;
        var pipe = Path.Combine(nested, "wait.json");
        if (!ContentDiscoveryTests.TryMakePipe(pipe))
            return;

        var start = new ProcessStartInfo("dotnet") { RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var argument in new[] { typeof(ImportCommand).Assembly.Location, "rules", source.Root, _content, "--skill-content", game })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var stderr = process.StandardError.ReadToEndAsync();
        var stdout = process.StandardOutput.ReadToEndAsync();
        try
        {
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }
        }

        Assert.Equal(1, process.ExitCode);
        var error = await stderr;
        Assert.Contains("rules/skills/nested/wait.json", error);
        Assert.Contains("isn't a regular file", error);
        Assert.DoesNotContain("Rules import summary", await stdout);
        Assert.False(Directory.Exists(Path.Combine(_content, "rules")));
    }

    private static string[] Snapshot(string root) => Directory.GetFiles(root, "*", SearchOption.AllDirectories)
        .Order(StringComparer.Ordinal).Select(file => $"{Path.GetRelativePath(root, file)}={File.ReadAllText(file)}").ToArray();

    [Theory]
    [InlineData("ch->abilities.str = 11;", "ch->abilities.str = -2147483648;", "roll_abilities", "str")]
    [InlineData("case CLASS_MAGIC_USER:", "case CLASS_WARRIOR:\ncase CLASS_MAGIC_USER:", "roll_abilities", "warrior")]
    [InlineData("SET_SKILL(ch, SKILL_PICK_LOCK, 10);", "SET_SKILL(ch, SKILL_PICK_LOCK, 10);\nbreak;\ncase CLASS_WARRIOR:", "do_start", "warrior")]
    public async Task StartingSourceFailuresAreControlled(string original, string changed, string function, string detail)
    {
        using var source = new LegacySourceCopy(LegacyRoot);
        source.Edit("act.wizard.c", text => text.Replace(original, changed));
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => ImportAsync(source.Root));
        Assert.Contains($"act.wizard.c {function}()", error.Message);
        Assert.Contains(detail, error.Message);
        Assert.False(Directory.Exists(Path.Combine(_content, "rules")));
    }

    [Theory]
    [InlineData("case CLASS_WARRIOR:\n    SET_SKILL(ch, SKILL_PICK_LOCK, 10);\n    break;", "")]
    [InlineData("SET_SKILL(ch, SKILL_PICK_LOCK, 10);", "/* grant missing */")]
    public async Task GrantBearingClassesNeedAnActualSourceGrant(string original, string changed)
    {
        using var source = new LegacySourceCopy(LegacyRoot);
        source.Edit("act.wizard.c", text => text.Replace("CLASS_WARRIOR", "CLASS_RANGER").Replace(
            original.Replace("CLASS_WARRIOR", "CLASS_RANGER"), changed));
        foreach (var file in new[] { "limits.c", "fight.c", "structs.h", "constants.c" })
            source.Edit(file, text => text.Replace("CLASS_WARRIOR", "CLASS_RANGER").Replace("\"warrior\"", "\"ranger\"") +
                (file == "structs.h" ? "\n#define CLASS_WARRIOR 8\n" : ""));
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => ImportAsync(source.Root));
        Assert.Contains("act.wizard.c do_start()", error.Message);
        Assert.Contains("ranger", error.Message);
        Assert.False(Directory.Exists(Path.Combine(_content, "rules")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SkillIdentityUtf8RulesMatchServerIncludingTheBom(bool utf16)
    {
        using var source = new LegacySourceCopy(LegacyRoot);
        SkillTree.Shipped().WriteTo(source.Root);
        var hunt = Path.Combine(source.Root, "rules/skills/hunt.json");
        File.WriteAllText(hunt, File.ReadAllText(hunt), utf16 ? System.Text.Encoding.Unicode : System.Text.Encoding.UTF8);
        var server = ContentLoader.ReadSkills(source.Root);
        if (utf16)
        {
            Assert.False(server.Catalog.TryResolve("hunt", out _));
            Assert.Contains("hunt.json", Assert.Throws<InvalidDataException>(() => RulesImportSkillCatalog.Read(source.Root)).Message);
        }
        else
        {
            Assert.True(server.Catalog.TryResolve("hunt", out var expected));
            Assert.True(RulesImportSkillCatalog.Read(source.Root).TryResolve("hunt", out var actual));
            Assert.Equal(expected, actual);
        }
    }

    [Fact]
    public void AllSkillIdentityConflictsAreReportedAcrossTheCatalog()
    {
        using var source = new LegacySourceCopy(LegacyRoot);
        var fixture = SkillTree.Shipped();
        fixture.Text("nested/a.json", """{"version":1,"id":315,"slug":"backstab","name":"A","status":"planned"}""");
        var disabled = fixture.Copy(315, "nested/b.json", 315, "Disabled copy");
        disabled["slug"] = "backstab";
        disabled["status"] = "disabled";
        fixture.WriteTo(source.Root);
        var error = Assert.Throws<InvalidDataException>(() => RulesImportSkillCatalog.Read(source.Root)).Message;
        var server = ContentLoader.ReadSkills(source.Root);
        foreach (var file in new[] { "nested/a.json", "nested/b.json", "backstab.json" })
        {
            Assert.Contains(error.Split(Environment.NewLine), line => line.Contains("Ambiguous skill ID 315") && line.Contains(file));
            Assert.Contains(error.Split(Environment.NewLine), line => line.Contains("Ambiguous skill slug 'backstab'") && line.Contains(file));
            Assert.Contains(server.Findings, finding => finding.File == $"rules/skills/{file}" && finding.Category == SkillFinding.DuplicateId);
            Assert.Contains(server.Findings, finding => finding.File == $"rules/skills/{file}" && finding.Category == SkillFinding.DuplicateSlug);
        }
    }

    private sealed class LegacySourceCopy : IDisposable
    {
        public string Root { get; } = Directory.CreateTempSubdirectory("elitemud-rules-source-").FullName;

        public LegacySourceCopy(string source)
        {
            var target = Directory.CreateDirectory(Path.Combine(Root, "src")).FullName;
            foreach (var file in Directory.EnumerateFiles(Path.Combine(source, "src")))
                File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        }

        public void Edit(string file, Func<string, string> change)
        {
            var path = Path.Combine(Root, "src", file);
            File.WriteAllText(path, change(File.ReadAllText(path)));
        }

        public void Dispose() => Directory.Delete(Root, recursive: true);
    }

    private Task<LegacyImportLog> ImportAsync() => ImportAsync(LegacyRoot);

    private Task<LegacyImportLog> ImportAsync(string legacyRoot, AbilityCatalog<SkillId>? catalog = null) =>
        new LegacyRulesImporter().ImportAsync(legacyRoot, _content, CancellationToken.None, catalog ?? Catalog).AsTask();

    private JsonElement Read(string relativePath) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(_content, relativePath))).RootElement;

    private static string[] Strings(JsonElement array) =>
        array.EnumerateArray().Select(item => item.GetString()!).ToArray();

    private static void AssertLogged(LegacyImportLog log, LegacyImportSeverity severity, string category, string text) =>
        Assert.Contains(log.Messages, m => m.Severity == severity && m.Category == category && m.Text.Contains(text));
}

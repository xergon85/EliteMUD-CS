using EliteMud.Game;
using System.Text.Json.Nodes;
using EliteMud.Server;

namespace EliteMud.Tests.Server;

public sealed class ClassFileMigrationTests : IDisposable
{
    private const string Wizard = "rules/classes/nested/blue.json";
    private readonly string _content = Path.Combine(Path.GetTempPath(), $"elitemud-class-files-{Guid.NewGuid():N}", "content");

    public ClassFileMigrationTests()
    {
        var shipped = Path.Combine(RealWorld.RepositoryRoot, "content");
        foreach (var tree in new[] { "rules", "races", "progression" })
        {
            foreach (var file in Directory.GetFiles(Path.Combine(shipped, tree), "*.json", SearchOption.AllDirectories))
                Copy(file, Path.GetRelativePath(shipped, file));
        }

        Directory.CreateDirectory(FilePath("rules/classes/nested"));
        File.Move(FilePath("rules/classes/wizard.json"), FilePath(Wizard));
    }

    [Fact]
    public void WizardCanMoveAndRenameWithoutChangingIdentity()
    {
        var first = ServerBootstrap.BuildRules(_content);
        ServerBootstrap.StopOnBrokenRules(first);
        File.Move(FilePath(Wizard), FilePath("rules/classes/another-name.json"));
        var second = ServerBootstrap.BuildRules(_content);
        ServerBootstrap.StopOnBrokenRules(second);

        var wizard = second.Rules.Classes["wizard"];
        Assert.Equal("i", wizard.MenuKey);
        Assert.Equal(first.Rules.Classes["wizard"].Titles, wizard.Titles);
        Assert.Contains(second.Rules.Races["human"].AllowedClasses, allowed => ReferenceEquals(wizard, allowed));
        Assert.Equal(first.Rules.Classes["wizard"].XpCurve.XpNeeded(20), wizard.XpCurve.XpNeeded(20));
        Assert.Equal(first.Rules.Classes["wizard"].Thac0(20), wizard.Thac0(20));
    }

    [Theory]
    [InlineData("version", null, "version")]
    [InlineData("version", "1.0", "version")]
    [InlineData("version", "\"1\"", "version")]
    [InlineData("Version", "1", "version")]
    [InlineData("strengthBonus", null, "strengthBonus")]
    [InlineData("strengthBonus", "\"false\"", "strengthBonus")]
    [InlineData("strengthBonuss", "false", "strengthBonuss")]
    [InlineData("primeStats", "[\"int\",\"constitution\"]", "primeStats[1]")]
    [InlineData("family", null, "family")]
    [InlineData("famly", "\"magic-user\"", "famly")]
    [InlineData("family", "null", "family")]
    [InlineData("family", "[]", "family")]
    [InlineData("family", "\"absent-family\"", "family")]
    [InlineData("id", "\"Wizard\"", "id")]
    [InlineData("id", "\" magic-user\"", "id")]
    [InlineData("id", "\"magic--user\"", "id")]
    [InlineData("id", "\"../wizard\"", "id")]
    [InlineData("xpCurve", "\"wrong-curve\"", "xpCurve")]
    [InlineData("startingModifiers", null, "startingModifiers")]
    [InlineData("startingModifiers", "{\"str\":1.0}", "startingModifiers.str")]
    [InlineData("startingModifiers", "{\"str\":1,\"STR\":2}", "startingModifiers.str")]
    [InlineData("startingModifiers", "{\"luck\":1}", "startingModifiers.luck")]
    [InlineData("startingAttributes", "{}", "startingAttributes")]
    [InlineData("startingSkills", "{}", "startingSkills")]
    [InlineData("startingSkills", "[{\"legacySkillId\":334,\"proficiency\":75}]", "startingSkills[0].legacySkillId")]
    [InlineData("startingSkills", "[{\"skill\":\"cure-light\",\"proficiency\":75}]", "startingSkills[0].skill")]
    [InlineData("startingSkills", "[{\"skill\":334,\"proficiency\":75}]", "startingSkills[0].skill")]
    [InlineData("startingSkills", "[{\"skill\":\"sneek\",\"proficiency\":75}]", "startingSkills[0].skill")]
    [InlineData("startingSkills", "[{\"skill\":\"hunt\",\"proficiency\":101}]", "startingSkills[0].proficiency")]
    public void InvalidMovedClassIsReportedThroughStartupAndValidation(string field, string? value, string writtenPath)
    {
        Edit(Wizard, json =>
        {
            if (value is null)
                json.Remove(field);
            else
                json[field] = JsonNode.Parse(value);
        });

        CheckRefusal(Wizard, writtenPath);
    }

    [Fact]
    public void AnInvalidVersionStillClaimsItsId()
    {
        const string other = "rules/classes/another-wizard.json";
        Copy(FilePath(Wizard), other);
        Edit(other, json => json["version"] = 99);
        var rules = ServerBootstrap.BuildRules(_content);

        Assert.False(rules.Rules.Classes.ContainsKey("wizard"));
        Assert.Contains(rules.LoadErrors, error => error.Contains(Wizard) && error.Contains(other) && error.Contains("wizard"));
        CheckRefusal(other, "99");
    }

    [Fact]
    public void OldRulesProduceOneMigrationFindingWithoutClaimingIds()
    {
        Copy(FilePath(Wizard), "classes/wizard.json");
        var rules = ServerBootstrap.BuildRules(_content);
        Assert.True(rules.Rules.Classes.ContainsKey("wizard"));
        var error = Assert.Single(rules.LoadErrors);
        Assert.Contains("rules/classes/", error);
        Assert.Contains("version 1", error);
        Assert.Contains("docs/content-schema.md", error);
    }

    [Fact]
    public void NestedFamilyMovesAndAnotherCanBeAddedByContentAlone()
    {
        const string family = "rules/class-families/orders/adepts.json";
        Directory.CreateDirectory(FilePath("rules/class-families/orders"));
        File.Move(FilePath("rules/class-families/magic-user.json"), FilePath(family));
        Edit(family, json => json["name"] = "Adepts");
        var first = ServerBootstrap.BuildRules(_content);
        ServerBootstrap.StopOnBrokenRules(first);
        Assert.Same(first.Rules.Classes["wizard"].Family, first.Rules.Classes["illusionist"].Family);
        Assert.Equal("Adepts", first.Rules.ClassFamilies["magic-user"].Name);

        File.WriteAllText(FilePath("rules/class-families/orders/new.json"), """{"id":"arcane-order","version":1,"name":"Arcane Order"}""");
        Edit(Wizard, json => json["family"] = "arcane-order");
        var second = ServerBootstrap.BuildRules(_content);
        ServerBootstrap.StopOnBrokenRules(second);
        Assert.Same(second.Rules.ClassFamilies["arcane-order"], second.Rules.Classes["wizard"].Family);
        Assert.Equal("magic-user", second.Rules.Classes["illusionist"].Family.Id);
        Assert.Equal(first.Rules.Classes["wizard"].MenuKey, second.Rules.Classes["wizard"].MenuKey);
    }

    [Fact]
    public void AClericClassCannotSatisfyAMissingClericFamily()
    {
        File.Delete(FilePath("rules/class-families/cleric.json"));
        CheckRefusal("rules/classes/paladin.json", "family 'cleric'");
    }

    [Fact]
    public void FamilyClaimsAreCollectedAlongsideIndependentClassErrors()
    {
        const string baseline = "rules/class-families/cleric.json";
        const string other = "rules/class-families/orders/other.json";
        Copy(FilePath(baseline), other);
        Edit(other, json => { json["version"] = 99; json["name"] = " "; json["extra"] = "text"; });
        Edit(Wizard, json => json.Remove("strengthBonus"));
        var rules = ServerBootstrap.BuildRules(_content);
        Assert.False(rules.Rules.ClassFamilies.ContainsKey("cleric"));
        Assert.Contains(rules.LoadErrors, error => error.Contains(baseline) && error.Contains(other));
        Assert.Contains(rules.LoadErrors, error => error.Contains(other) && error.Contains("name requires nonblank"));
        Assert.Contains(rules.LoadErrors, error => error.Contains(other) && error.Contains("extra isn't a field"));
        CheckRefusal(other, "99");
        CheckRefusal(Wizard, "strengthBonus is required");
    }

    [Fact]
    public void MenuCollisionReportsBothWrittenPaths()
    {
        const string rival = "rules/classes/illusionist.json";
        Edit(rival, json => json["menuKey"] = "i");
        var rules = ServerBootstrap.BuildRules(_content);
        Assert.Contains(rules.LoadErrors, error => error.Contains(rival) && error.Contains(Wizard) && error.Contains("menuKey 'i'"));
        CheckRefusal(Wizard, "menuKey 'i'");
    }

    [Fact]
    public void AReadableMenuCollisionIsFoundEvenWhenTheMovedClassHasABrokenCurve()
    {
        const string rival = "rules/classes/illusionist.json";
        Edit(rival, json => json["menuKey"] = "i");
        Edit(Wizard, json => json["xpCurve"] = "missing-curve");
        var rules = ServerBootstrap.BuildRules(_content);
        Assert.Contains(rules.LoadErrors, error => error.Contains(Wizard) && error.Contains("xpCurve 'missing-curve'"));
        Assert.Contains(rules.LoadErrors, error => error.Contains(Wizard) && error.Contains(rival) && error.Contains("menuKey 'i'"));
    }

    [Theory]
    [InlineData("xpCurve", "mage", "progression/xp-curves/mage.json")]
    [InlineData("levelUpProfile", "mage", "progression/level-up/mage.json")]
    public void AProgressionListOmittingAMovedClassNamesTheWrittenReference(string field, string id, string list)
    {
        Edit(Wizard, json => { json.Remove(field); json[field.ToUpperInvariant()] = id; });
        Edit(list, json => json["classes"]!.AsArray().RemoveAt(json["classes"]!.AsArray().Select(node => node!.GetValue<string>()).ToList().IndexOf("wizard")));
        CheckRefusal(Wizard, field.ToUpperInvariant());
    }

    [Fact]
    public void ValidationKeepsReadingLaterRowsInOneDocument()
    {
        Edit(Wizard, json =>
        {
            var titles = json["titles"]!.AsArray();
            titles[0] = null;
            titles[39]!["femlae"] = "mistyped";
            json["startingSkills"] = JsonNode.Parse("""
                [{"skill":"hunt","proficiency":75},{"skill":"hunt","proficiency":80},{"skill":"hunt","proficiency":"75"}]
                """);
        });
        var rules = ServerBootstrap.BuildRules(_content);
        foreach (var path in new[] { "titles[0]", "titles[39].femlae", "startingSkills[1].skill", "startingSkills[2].proficiency" })
            Assert.Contains(rules.LoadErrors, error => error.Contains(Wizard) && error.Contains(path));
        CheckRefusal(Wizard, "titles[39].femlae");
    }

    [Fact]
    public void ModifiersMayBeEmptyOrNegativeAndCommentsAndPropertyCaseAreAccepted()
    {
        Edit(Wizard, json => json["startingModifiers"] = new JsonObject());
        Edit("rules/classes/illusionist.json", json => json["startingModifiers"] = new JsonObject { ["Str"] = -1 });
        File.WriteAllText(FilePath(Wizard), "// class at a new path\n" + File.ReadAllText(FilePath(Wizard)).Replace("\"version\"", "\"VERSION\""));
        var rules = ServerBootstrap.BuildRules(_content);
        ServerBootstrap.StopOnBrokenRules(rules);
        Assert.Empty(rules.Rules.Classes["wizard"].StartingModifiers);
        Assert.Equal(-1, rules.Rules.Classes["illusionist"].StartingModifiers["str"]);
    }

    [Fact]
    public void StartingSkillsTrackOnlyCanonicalSlugsAndStatuses()
    {
        Directory.CreateDirectory(FilePath("rules/skills/renamed"));
        foreach (var skill in new[] { "hunt", "backstab" })
        {
            var path = $"rules/skills/renamed/{skill}-file.json";
            File.Move(FilePath($"rules/skills/{skill}.json"), FilePath(path));
            Edit(path, json => json["name"] = $"Renamed {skill}");
        }
        var renamed = ServerBootstrap.BuildRules(_content);
        ServerBootstrap.StopOnBrokenRules(renamed);
        Assert.Equal(new StartingSkill(new(334), 75), Assert.Single(renamed.Rules.Classes["ranger"].StartingSkills));
        Assert.Equal(new StartingSkill(new(315), 20), renamed.Rules.Classes["assassin"].StartingSkills[^1]);
        Assert.True(renamed.SkillRegistry.TryGetActiveSkill(new(315), out _));

        Edit("rules/skills/renamed/backstab-file.json", json => json["status"] = "disabled");
        var disabled = ServerBootstrap.BuildRules(_content);
        ServerBootstrap.StopOnBrokenRules(disabled);
        Assert.Equal(new StartingSkill(new(315), 20), disabled.Rules.Classes["assassin"].StartingSkills[^1]);
        Assert.False(disabled.SkillRegistry.TryGetActiveSkill(new(315), out _));

        Edit("rules/skills/renamed/hunt-file.json", json => json["status"] = "disabled");
        CheckRefusal("rules/classes/ranger.json", "startingSkills[0].skill");
    }

    [Fact]
    public void LegacyOnlyStartsWithTheMigrationInstructionWithoutCascadingClassReferences()
    {
        var old = FilePath("classes");
        Directory.Move(FilePath("rules/classes"), old);
        Directory.Delete(FilePath("rules/class-families"), recursive: true);
        var rules = ServerBootstrap.BuildRules(_content);
        Assert.StartsWith("classes/: move class documents", Assert.Single(rules.LoadErrors));
        var refusal = Assert.Throws<ContentConfigurationException>(() => ServerBootstrap.StopOnBrokenRules(rules));
        Assert.Contains("1 problem(s)", refusal.Message);
        using var output = new StringWriter();
        ServerBootstrap.ValidateContent(_content, output);
        Assert.Single(output.ToString().Split('\n'), line => line.StartsWith("Error\tBroken rules content"));
    }

    [Fact]
    public void EmptyOldDirectoryAndHiddenFilesAreHarmless()
    {
        Directory.CreateDirectory(FilePath("classes"));
        File.WriteAllText(FilePath("classes/.ignored.json"), "not JSON");
        File.WriteAllText(FilePath("rules/classes/.ignored.json"), "not JSON");
        var rules = ServerBootstrap.BuildRules(_content);
        ServerBootstrap.StopOnBrokenRules(rules);
    }

    [Fact]
    public void ClassAndFamilyDiscoveryRejectLinksAtTheirWrittenPaths()
    {
        const string classLink = "rules/classes/link.json";
        const string familyLink = "rules/class-families/link.json";
        File.CreateSymbolicLink(FilePath(classLink), FilePath(Wizard));
        File.CreateSymbolicLink(FilePath(familyLink), FilePath("rules/class-families/cleric.json"));
        CheckRefusal(classLink, "is a link");
        CheckRefusal(familyLink, "is a link");
    }

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(_content)!, recursive: true);

    private void CheckRefusal(string file, string field)
    {
        var rules = ServerBootstrap.BuildRules(_content);
        Assert.Contains(rules.LoadErrors, error => error.Contains(file) && error.Contains(field));
        var refusal = Assert.Throws<ContentConfigurationException>(() => ServerBootstrap.StopOnBrokenRules(rules));
        Assert.Contains(file, refusal.Message);
        using var output = new StringWriter();
        Assert.NotEqual(0, ServerBootstrap.ValidateContent(_content, output));
        Assert.Contains(output.ToString().Split('\n'), line => line.Contains(file) && line.Contains(field));
    }

    private void Edit(string relativePath, Action<JsonObject> change)
    {
        var file = FilePath(relativePath);
        var json = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        change(json);
        File.WriteAllText(file, json.ToJsonString());
    }

    private string FilePath(string relativePath) => Path.Combine(_content, relativePath);

    private void Copy(string source, string relativePath)
    {
        var file = FilePath(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.Copy(source, file);
    }
}

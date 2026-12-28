using System.Text.Json.Nodes;
using EliteMud.Application.Skills;
using EliteMud.Application.World.Validation;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Skills;

/// <summary>Individual skills are content documents whose paths never determine identity or availability.</summary>
public sealed class SkillFileTests : IDisposable
{
    private readonly SkillContent _content = new();

    public void Dispose() => _content.Dispose();

    [Fact]
    public void TheShippedSkills_AreOneFileEach_AtVersion1_AndKeepTheirLegacyIds()
    {
        var tree = SkillTree.Shipped();
        var read = ContentLoader.ReadSkills(Path.Combine(RealWorld.RepositoryRoot, "content"));

        Assert.Equal(88, tree.Skills.Count);
        Assert.All(tree.Skills, skill => Assert.Equal(1, (int)skill.Value["version"]!));
        Assert.Empty(read.Findings);
        Assert.Equal(88, read.Catalog.Entries.Count);
        Assert.Equal(new AbilityIdentity<SkillId>(new SkillId(338), "tumble", "tumble", AbilityStatus.Planned),
            Assert.Single(read.Catalog.Entries, entry => entry.Id == new SkillId(338)));
        Assert.Equal([304, 315, 317, 318, 323, 324, 325, 326, 327, 328, 333, 363, 377, 385], read.Skills.Keys.Select(id => id.Value).Order());
        Assert.All(read.Skills.Values, skill => Assert.Equal(new ContentSource(tree.FileOf(skill.Id.Value)), skill.Source));
        Assert.All(read.Skills.Values,
            skill => Assert.Equal((string)tree.Skill(skill.Id.Value)["description"]!, skill.Description));

        var rules = ServerBootstrap.BuildRules(Path.Combine(RealWorld.RepositoryRoot, "content"));
        Assert.Empty(rules.SkillFindings);
        Assert.Equal(8, rules.SkillRegistry.GetAllActiveSkills().Count);
        Assert.Equal(2, rules.SkillRegistry.GetAllPassiveSkills().Count);
        Assert.Equal([1, 3, 5, 15, 16, 30, 32, 79, 90], rules.SpellRegistry.GetAllSpells().Select(spell => spell.Id.Value).Order());
    }

    [Fact]
    public void LookupConflicts_UseLowestId_WhateverThePaths()
    {
        foreach (var reverse in new[] { false, true })
        {
            var tree = SkillTree.Shipped();
            tree.Move(323, reverse ? "z/kick.json" : "a/kick.json");
            tree.Copy(323, reverse ? "a/copy.json" : "z/copy.json", 400, "KICK")
                .Remove("command"); // a word is one skill's
            var content = _content.Folder(tree);

            var metadata = ContentLoader.ReadSkills(content).Skills;
            var registry = new SkillMetadataRegistry(metadata);

            Assert.Equal(323, registry.GetByName("kick")!.Id.Value);
        }
    }

    [Fact]
    public void FormulaAndClassReferenceLocations_PreserveEveryWrittenParentSpelling()
    {
        var tree = SkillTree.Shipped();
        var dodge = tree.Skill(318);
        var mechanics = dodge["mechanics"]!.DeepClone().AsObject();
        mechanics.Remove("activationFormula");
        mechanics["AcTiVationFormula"] = "return unknownName";
        dodge.Remove("mechanics");
        dodge["MeCHanics"] = mechanics;

        var track = tree.Skill(333);
        var restrictions = track["classRestrictions"]!.DeepClone().AsArray();
        restrictions[0]!["class"] = "not-a-class";
        var firstRestriction = restrictions[0]!.AsObject();
        var className = firstRestriction["class"]!.DeepClone();
        firstRestriction.Remove("class");
        firstRestriction["cLaSs"] = className;
        track.Remove("classRestrictions");
        track["CLASSRestrictions"] = restrictions;

        var content = _content.Folder(tree);
        var rules = ServerBootstrap.BuildRules(content);
        var formula = Assert.Single(ServerBootstrap.CheckFormulas(
            rules.Formulas, rules.SkillRegistry, rules.SpellRegistry, rules.Rules));
        var classReference = Assert.Single(RulesContentLoader.CheckClassReferences(
            rules.Rules, rules.Skills.GetAll(), rules.Spells.GetAll()));

        Assert.Contains("rules/skills/dodge.json, MeCHanics.AcTiVationFormula", formula);
        Assert.Contains("rules/skills/track.json, CLASSRestrictions[0].cLaSs", classReference);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARepeatedIdAndADuplicateClaim_LeaveEveryCopyOut_AndReportTheirFiles(bool reverse)
    {
        var tree = SkillTree.Shipped();
        var originalPath = reverse ? "a/kick.json" : "z/kick.json";
        var copyPath = reverse ? "z/kick-copy.json" : "a/kick-copy.json";
        tree.Move(323, originalPath);
        var copy = tree.Copy(323, copyPath, 323, "kick copy");
        copy["waitStateRounds"] = "three";
        var text = tree.Skill(324).ToJsonString();
        tree.Text("bash.json", text.Replace("\"id\":324", "\"id\":324,\"ID\":324", StringComparison.Ordinal));

        var content = _content.Folder(tree);
        var rules = SkillContent.Check(content, clashes: 2);

        Assert.Equal(new[] { $"rules/skills/{originalPath}, id", $"rules/skills/{copyPath}, id" }
                .Order(StringComparer.Ordinal),
            rules.AbilityClashes.Select(clash => clash.Location.Split(" (")[0]).Order(StringComparer.Ordinal));
        Assert.Contains(rules.SkillFindings, finding => finding.File == $"rules/skills/{copyPath}"
                                                       && finding.Path == "waitStateRounds");
        Assert.Contains(rules.SkillFindings, finding => finding.File == "rules/skills/bash.json"
                                                       && finding.Path == "id" && finding.Message.Contains("twice"));
        Assert.DoesNotContain(rules.Skills.GetAll(), skill => skill.Id.Value == 323);
    }

    [Fact]
    public void InvalidEffectText_LeavesOnlyItsSkillOutOfStartupAndValidation()
    {
        var tree = SkillTree.Shipped();
        tree.Skill(324)["onHit"]![0]!["fallsTo"] = "invalid-text";
        tree.Rewrite(324, json => json.Replace("invalid-text", @"\uD800"));

        var rules = SkillContent.Check(_content.Folder(tree));

        var finding = Assert.Single(rules.SkillFindings);
        Assert.Equal(ContentSeverity.Error, finding.Severity);
        Assert.Equal("rules/skills/bash.json", finding.File);
        Assert.Equal("onHit[0].fallsTo", finding.Path);
        Assert.Contains("isn't valid Unicode", finding.Message);
        Assert.Equal(1, rules.DisabledSkills);
        Assert.Equal(13, rules.Skills.Count);
        Assert.False(rules.SkillRegistry.TryGetActiveSkill(new SkillId(324), out _));
        Assert.True(rules.SkillRegistry.TryGetActiveSkill(new SkillId(323), out _));
    }

    [Fact]
    public void BrokenDocuments_AreReportedAtTheirWrittenFields_AndValidSiblingsStillLoad()
    {
        var tree = SkillTree.Shipped();
        tree.Text("broken/not-json.json", "{ nope");
        tree.Text("broken/list.json", "[]");
        tree.Add("broken/no-version.json", new JsonObject { ["id"] = 900, ["name"] = "No version" });
        tree.Add("broken/text-version.json", new JsonObject { ["version"] = "1", ["id"] = 901, ["name"] = "Text version" });
        tree.Add("broken/version-99.json", new JsonObject { ["version"] = 99, ["id"] = 902, ["name"] = "Future" });
        tree.Text("broken/repeated.json", "{\"version\":1,\"id\":903,\"ID\":903,\"name\":\"Repeated\",\"slug\":\"repeated\",\"status\":\"active\"}");
        tree.Skill(333)["classRestrictions"]![0] = null;
        tree.Skill(325)["mechanics"]!["hitFormla"] = "return true";
        tree.Skill(323)["chnce"] = "return true";
        tree.Skill(323)["classRestrictions"]!.AsArray().Add(
            tree.Skill(323)["classRestrictions"]![0]!.DeepClone());
        var content = _content.Folder(tree);

        var rules = SkillContent.Check(content);

        Assert.Contains(rules.SkillFindings, finding => finding.File == "rules/skills/broken/not-json.json"
                                                       && finding.Message.Contains("isn't JSON at line"));
        Assert.Contains(rules.SkillFindings, finding => finding.File == "rules/skills/broken/list.json"
                                                       && finding.Message.Contains("takes an object, one skill"));
        Assert.Contains(rules.SkillFindings, finding => finding.File == "rules/skills/broken/no-version.json"
                                                       && finding.Path == "" && finding.Message.Contains("no version"));
        Assert.Contains(rules.SkillFindings, finding => finding.Path == "version" && finding.Message.Contains("is text"));
        Assert.Contains(rules.SkillFindings, finding => finding.Path == "version" && finding.Message.Contains("is 99"));
        Assert.Contains(rules.SkillFindings, finding => finding.File == "rules/skills/broken/repeated.json"
                                                       && finding.Path == "id" && finding.Message.Contains("twice"));
        Assert.Contains(rules.SkillFindings, finding => finding.Path == "classRestrictions[0]"
                                                       && finding.Message.Contains("null"));
        Assert.Contains(rules.SkillFindings, finding => finding.Path == "classRestrictions[9].class"
                                                       && finding.Message.Contains("already restricted at classRestrictions[0]"));
        foreach (var misspelt in new[] { "mechanics.hitFormla", "chnce" })
        {
            Assert.Contains(rules.SkillFindings, finding => finding.Path == misspelt
                                                           && finding.Message.Contains("isn't a field"));
        }

        Assert.Contains(rules.Skills.GetAll(), skill => skill.Id.Value == 324);
        Assert.DoesNotContain(rules.Skills.GetAll(), skill => skill.Id.Value == 323);
    }

    /// <summary>What skill files once had and nothing used: a file with one is told so, whatever is written there.</summary>
    [Theory]
    [InlineData("type", "\"Active\"")]
    [InlineData("category", "\"Support\"")]
    [InlineData("skillgainCooldown", "60")]
    [InlineData("minimumLevel", "1")]
    [InlineData("mechanics.requirements", "[]")]
    [InlineData("mechanics.effects", "[]")]
    [InlineData("mechanics.damageFormula", "\"return level\"")]
    [InlineData("mechanics.damageMultiplierFormula", "\"return 2\"")]
    public void AFieldThatNothingUses_IsAnErrorAtItsPlace_AndLeavesTheSkillOut(string path, string written)
    {
        var tree = SkillTree.Shipped();
        var rescue = tree.Skill(325);
        var inMechanics = path.StartsWith("mechanics.", StringComparison.Ordinal);
        var owner = inMechanics ? rescue["mechanics"]!.AsObject() : rescue;
        owner[path.Split('.')[^1]] = JsonNode.Parse(written);

        var rules = SkillContent.Check(_content.Folder(tree));

        var finding = Assert.Single(rules.SkillFindings);
        Assert.Equal(
            (ContentSeverity.Error, "rules/skills/rescue.json", path,
                inMechanics ? "isn't a field of skill mechanics" : "isn't a field of a skill"),
            (finding.Severity, finding.File, finding.Path, finding.Message));
        Assert.False(rules.SkillRegistry.IsAvailable(new SkillId(325)));
        Assert.True(rules.SkillRegistry.IsAvailable(new SkillId(333)));
    }

    /// <summary>A cost below 0 would make a wait shorter. 0 is a skill that costs nothing.</summary>
    [Fact]
    public void AWaitBelow0_IsAnErrorAtItsField_And0IsNot()
    {
        var tree = SkillTree.Shipped();
        tree.Skill(324)["waitStateRounds"] = -1;
        tree.Skill(323)["waitStateRounds"] = 0;

        var rules = SkillContent.Check(_content.Folder(tree));

        var finding = Assert.Single(rules.SkillFindings);
        Assert.Equal(("waitStateRounds", "is -1; it takes a whole number, 0 or more"), (finding.Path, finding.Message));
        Assert.DoesNotContain(rules.Skills.GetAll(), skill => skill.Id.Value == 324);
        Assert.True(rules.SkillRegistry.TryGetActiveSkill(new SkillId(323), out var kick));
        Assert.Equal(0, kick!.WaitStateRounds);
    }

    [Fact]
    public void OldBundleIsOneError_AndNoSkillsIsAWarningWithoutConstructionFailures()
    {
        const string bundle = "{\"version\":1,\"skills\":[]}";
        var oldOnly = _content.Folder(null, bundle: bundle);
        var oldRules = SkillContent.Check(oldOnly);
        Assert.Single(oldRules.SkillFindings, finding => finding.Category == SkillFinding.OldSkillFile);
        Assert.Empty(oldRules.Skills.GetAll());
        Assert.Equal(1, ServerBootstrap.ValidateContent(oldOnly, new StringWriter()));

        var absent = _content.Folder(null);
        var absentRules = SkillContent.Check(absent);
        Assert.Single(absentRules.SkillFindings, finding => finding.Severity == ContentSeverity.Warning);
        Assert.Empty(absentRules.Skills.GetAll());
        Assert.Empty(absentRules.SkillRegistry.GetAllActiveSkills());
        Assert.Empty(absentRules.SkillRegistry.GetAllPassiveSkills());
    }

    [Fact]
    public void OldBundleAlongsideFiles_DoesNotSupplyOrRestoreDefinitions()
    {
        const string bundle = "{\"version\":1,\"skills\":[]}";
        var tree = SkillTree.Shipped();
        tree.Remove(323);
        tree.Skill(324)["waitStateRounds"] = "three";
        // Without zones, which is an error of its own; the other is that the warriors' kick is no skill any more
        var content = _content.Folder(tree, zones: false, bundle: bundle);

        var rules = SkillContent.Check(content, world: 2);

        Assert.Single(rules.SkillFindings, finding => finding.Category == SkillFinding.OldSkillFile);
        Assert.Contains(rules.SkillFindings, finding => finding.File == "rules/skills/bash.json"
                                                       && finding.Path == "waitStateRounds");
        Assert.DoesNotContain(rules.Skills.GetAll(), skill => skill.Id.Value == 323);
        Assert.DoesNotContain(rules.Skills.GetAll(), skill => skill.Id.Value == 324);
        Assert.Equal(12, rules.Skills.Count);
    }

    [Fact]
    public void EmptySkillTree_IsOneWarning_AndLinkedSubtreesAreNotRead()
    {
        var empty = _content.Folder(new SkillTree());
        Directory.CreateDirectory(Path.Combine(empty, "rules", "skills"));
        var noFiles = SkillContent.Check(empty);
        var warning = Assert.Single(noFiles.SkillFindings);
        Assert.Equal((ContentSeverity.Warning, "rules/skills", "has no skill file, so the content defines no skill"),
            (warning.Severity, warning.Location, warning.Message));
        Assert.Equal(0, ServerBootstrap.ValidateContent(empty, new StringWriter()));

        var outside = Directory.CreateTempSubdirectory("elitemud-skill-outside-");
        try
        {
            File.WriteAllText(Path.Combine(outside.FullName, "secret.json"),
                "{\"version\":1,\"id\":999,\"name\":\"secret\"}");
            var content = _content.Folder(SkillTree.Shipped());
            var link = Path.Combine(content, "rules", "skills", "external");
            Directory.CreateSymbolicLink(link, outside.FullName);

            var linked = SkillContent.Check(content);

            Assert.Contains(linked.SkillFindings, finding => finding.File == "rules/skills/external"
                                                             && finding.Message == "is a link, which isn't followed");
            Assert.Equal(88, linked.Skills.Catalog.Entries.Count);
            Assert.Equal(14, linked.Skills.Count);
            Assert.DoesNotContain(linked.Skills.GetAll(), skill => skill.Id.Value == 999);
        }
        finally
        {
            outside.Delete(recursive: true);
        }
    }

    [Fact]
    public void Fixture_DoesNotLinkCaseVariantRulesOrWriteIntoItsRepository()
    {
        var repository = Directory.CreateTempSubdirectory("elitemud-skill-fixture-");
        try
        {
            var source = Directory.CreateDirectory(Path.Combine(repository.FullName, "content", "Rules"));
            var marker = Path.Combine(source.FullName, "keep.txt");
            File.WriteAllText(marker, "keep");
            using var fixture = new SkillContent(repository.FullName);

            var content = fixture.Folder(SkillTree.Shipped(), zones: false);

            Assert.DoesNotContain(Directory.GetDirectories(content), folder =>
                string.Equals(Path.GetFileName(folder), "Rules", StringComparison.OrdinalIgnoreCase)
                && new DirectoryInfo(folder).LinkTarget is not null);
            Assert.False(Directory.Exists(Path.Combine(source.FullName, "skills")));
            Assert.Equal("keep", File.ReadAllText(marker));
        }
        finally
        {
            repository.Delete(recursive: true);
        }
    }

    [Fact]
    public void BrokenExecutableFormulaAndClassReference_AreReportedAlongsideFileAndSpellErrors()
    {
        var tree = SkillTree.Shipped();
        tree.Skill(325)["mechanics"]!["hitFormla"] = "return true";
        tree.Skill(318)["mechanics"]!["activationFormula"] = "return unknownName";
        tree.Skill(333)["classRestrictions"]![0]!["class"] = "not-a-class";
        var spells = Tests.Spells.SpellTree.Shipped();
        spells.Text("broken.json", "[]");
        var content = _content.Folder(tree, spells: spells);

        var rules = ServerBootstrap.BuildRules(content);
        var output = new StringWriter();
        ServerBootstrap.ValidateContent(content, output);

        Assert.Contains(rules.SkillFindings, finding => finding.Path == "mechanics.hitFormla");
        Assert.Contains(ServerBootstrap.CheckFormulas(rules.Formulas, rules.SkillRegistry, rules.SpellRegistry, rules.Rules),
            error => error.Contains("rules/skills/dodge.json, mechanics.activationFormula"));
        Assert.Contains(RulesContentLoader.CheckClassReferences(rules.Rules, rules.Skills.GetAll(), rules.Spells.GetAll()),
            error => error.Contains("class 'not-a-class' doesn't exist"));
        Assert.Contains("Error\tMalformed skill\trules/skills/rescue.json, mechanics.hitFormla", output.ToString());
        Assert.Contains(output.ToString().Split(Environment.NewLine), line => line.Contains("activationFormula"));
        Assert.Contains("Error\tBroken rules content\trules/skills/track.json, classRestrictions[0].class", output.ToString());
        Assert.Contains("Error\tMalformed spell file\trules/spells/broken.json", output.ToString());
        Assert.Equal(9, rules.SpellRegistry.GetAllSpells().Count);

        Assert.Throws<ContentConfigurationException>(() => ServerBootstrap.StopOnBrokenRules(rules));
        tree.Skill(318)["mechanics"]!["activationFormula"] = "return (random(1,250) + damage) < skillPercent";
        tree.Skill(333)["classRestrictions"]![0]!["class"] = "ranger";
        tree.WriteTo(content);
        var repaired = ServerBootstrap.BuildRules(content);
        ServerBootstrap.StopOnBrokenRules(repaired);
        Assert.Contains(repaired.SkillFindings, finding => finding.Path == "mechanics.hitFormla");
        Assert.Contains(repaired.SpellFindings, finding => finding.File == "rules/spells/broken.json");
        Assert.Equal(9, repaired.SpellRegistry.GetAllSpells().Count);
    }
}

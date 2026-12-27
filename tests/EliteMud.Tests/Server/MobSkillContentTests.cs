using System.Text.RegularExpressions;
using EliteMud.Application.World.Validation;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Skills;

namespace EliteMud.Tests.Server;

/// <summary>
/// What a mob knows, read from the content (docs/intents/54-mob-skills.md): its class's skills, its own before them, the
/// mistakes in both, and the real files.
/// </summary>
public sealed class MobSkillContentTests : IDisposable
{
    private const int Soulhunter = 24006;
    private const int Horse = 9903;

    private static readonly string Content = Path.Combine(RealWorld.RepositoryRoot, "content");
    private static readonly string Zones = Path.Combine(RealWorld.RepositoryRoot, "zones");
    private static readonly MobByLevel ByLevel = ContentLoader.MobsByLevel(Content);
    private static readonly MobSkillContent Real = ContentLoader.MobSkills(Content);

    private const string Rat = """{ "Id": 3099, "Name": "rat", "ShortDescription": "a rat", "Level": 1 }""";

    private readonly List<IDisposable> _folders = [];
    private readonly string _content = Directory.CreateTempSubdirectory("elitemud-mobclass-").FullName;

    public void Dispose()
    {
        _folders.ForEach(folder => folder.Dispose());
        Directory.Delete(_content, recursive: true);
    }

    // ===== The class =====

    [Fact]
    public void TheShippedClasses_AreLegacysFive_WithoutAFinding()
    {
        Assert.Empty(Real.Findings);
        Assert.Equal(["cleric", "magic-user", "normal", "thief", "warrior"], Real.Classes.All.Select(known => known.Id));
        Assert.Equal(MobClass.Required.Order(), Real.Classes.All.Select(known => known.Id).Order());
    }

    [Theory]
    [InlineData("Warrior", 10,
        "bash 60, disarm-foe 75, fourth-attack 10, kick 60, scout 95, second-attack 30, third-attack 20, track 95")]
    [InlineData("Thief", 30, "circle-around 30, scout 95, second-attack 30, track 95")]
    [InlineData("MagicUser", 60, EverythingAt60)]
    [InlineData("Cleric", 60, EverythingAt60)]
    [InlineData("Normal", 60, EverythingAt60)]
    [InlineData("magic-user", 60, EverythingAt60)]
    [InlineData(null, 60, EverythingAt60)]
    public void AClass_GivesItsSkills_AtTheMobsLevel(string? mobClass, int level, string known)
    {
        foreach (var mob in LoadBothWays(Mob(mobClass, level)))
        {
            Assert.Equal(known, Known(mob));
        }
    }

    /// <summary>Dodge is twice the level, and never above 100.</summary>
    private const string EverythingAt60 =
        "dodge 100, fourth-attack 60, martial-arts 60, parry 60, scout 95, second-attack 100, third-attack 100, " +
        "track 95, tumble 60";

    // ===== Its own =====

    [Fact]
    public void ItsOwnSkillsWin_OneAtATime_AndAWrittenZeroIsNotKnown()
    {
        var mob = Mob("MagicUser", 10, """{ "dodge": 0, "parry": 80, "dual-wield": "Level2", "kick": 40 }""");

        foreach (var loaded in LoadBothWays(mob))
        {
            Assert.Equal(
                "dual-wield 20, fourth-attack 10, kick 40, martial-arts 10, parry 80, scout 95, second-attack 30, " +
                "third-attack 20, track 95, tumble 10",
                Known(loaded));
        }
    }

    [Fact]
    public void TheRealSoulhunter_KnowsItsOwnAndItsClasss()
    {
        Assert.Equal(
            "circle-around 100, dual-wield 90, martial-arts 100, scout 95, second-attack 100, track 95",
            Known(RealWorld.State.MobDefinitions[Soulhunter]));
    }

    // ===== Mistakes =====

    public static TheoryData<string, string, string, string> Mistakes => new()
    {
        { "\"doge\": 40", ".doge", MobSkillBinder.UnknownSkill, "'doge' is not a skill (did you mean 'dodge'?)" },
        { "\"Skill_318\": 40", ".Skill_318", MobSkillBinder.UnknownSkill, "'Skill_318' is not a skill" },
        { "\"dodge\": 101", ".dodge", MobSkillBinder.MalformedSkill, "101 is not a percent from 0 to 100" },
        { "\"dodge\": -1", ".dodge", MobSkillBinder.MalformedSkill, "-1 is not a percent from 0 to 100" },
        { "\"dodge\": 1.5", ".dodge", MobSkillBinder.MalformedSkill, "1.5 is not a percent from 0 to 100" },
        { "\"dodge\": \"Level4\"", ".dodge", MobSkillBinder.MalformedSkill, "'Level4' is not a percent from 0 to 100" },
        { "\"dodge\": \"90\"", ".dodge", MobSkillBinder.MalformedSkill, "'90' is not a percent from 0 to 100" },
        { "\"dodge\": null", ".dodge", MobSkillBinder.MalformedSkill, "null is not a percent from 0 to 100" }
    };

    /// <summary>One error at the skill; the mob's other skill, its class's and the other mob load.</summary>
    [Theory]
    [MemberData(nameof(Mistakes))]
    public void AMistakeInAMobsOwn_IsOneErrorAtItsSkill(string wrong, string field, string category, string message)
    {
        var troll = Mob("Warrior", 10, $"{{ {wrong}, \"parry\": 33 }}");

        foreach (var (file, mobs, findings) in LoadWithMistakes(troll, Real))
        {
            var finding = Assert.Single(findings);
            Assert.Equal((ContentSeverity.Error, category), (finding.Severity, finding.Category));
            Assert.Equal($"{file}, mob 3098 (a troll), Skills{field}", finding.Location);
            Assert.StartsWith(message, finding.Message);
            Assert.Equal(
                "bash 60, disarm-foe 75, fourth-attack 10, kick 60, parry 33, scout 95, second-attack 30, " +
                "third-attack 20, track 95",
                Known(mobs.Single(mob => mob.Id == 3098)));
            Assert.Contains(mobs, mob => mob.Id == 3099);
        }
    }

    [Theory]
    [MemberData(nameof(Mistakes))]
    public void AMistakeInAClass_IsOneErrorAtItsSkill(string wrong, string field, string category, string message)
    {
        var classes = Classes(("warrior", ClassFile("warrior", $"{{ {wrong}, \"kick\": 60 }}")));

        var finding = Assert.Single(classes.Findings);
        Assert.Equal((ContentSeverity.Error, category), (finding.Severity, finding.Category));
        Assert.Equal($"mob-classes/warrior.json, class warrior (Test), skills{field}", finding.Location);
        Assert.StartsWith(message, finding.Message);
        foreach (var (_, mobs, findings) in LoadWithMistakes(Mob("Warrior", 10), classes))
        {
            Assert.Empty(findings);
            Assert.Equal("kick 60", Known(mobs.Single(mob => mob.Id == 3098)));
        }
    }

    [Theory]
    [InlineData("[]", "a list")]
    [InlineData("""[ "Skill_318:40" ]""", "a list")]
    [InlineData("null", "null")]
    [InlineData("\"dodge\"", "'dodge'")]
    [InlineData("40", "40")]
    public void SkillsThatAreNotAnObject_AreOneError_AndCountAsNotWritten(string written, string shown)
    {
        var message = $"{shown} is not an object of skills and percents, such as {{ \"dodge\": 40 }}";

        foreach (var (file, mobs, findings) in LoadWithMistakes(Mob("Thief", 30, written), Real))
        {
            Assert.Equal(
                new ContentFinding(ContentSeverity.Error, MobSkillBinder.MalformedSkill,
                    $"{file}, mob 3098 (a troll), Skills", message),
                Assert.Single(findings));
            Assert.Equal("circle-around 30, scout 95, second-attack 30, track 95",
                Known(mobs.Single(mob => mob.Id == 3098)));
        }

        Assert.Equal(
            new ContentFinding(ContentSeverity.Error, MobSkillBinder.MalformedSkill,
                "mob-classes/thief.json, class thief (Test), skills", message),
            Assert.Single(Classes(("thief", ClassFile("thief", written))).Findings));
    }

    // ===== Classes that aren't there =====

    [Fact]
    public void AnUnknownClass_IsAWarning_AndTheMobIsNormal()
    {
        foreach (var (file, mobs, findings) in LoadWithMistakes(Mob("Theif", 60), Real))
        {
            Assert.Equal(
                new ContentFinding(ContentSeverity.Warning, MobClasses.UnknownClass, $"{file}, mob 3098 (a troll), Class",
                    "'Theif' is not a mob class (did you mean 'thief'?); the mob gets the skills of 'normal'"),
                Assert.Single(findings));
            Assert.Equal(EverythingAt60, Known(mobs.Single(mob => mob.Id == 3098)));
        }
    }

    /// <summary>It is told once, at the file, and not at every thief.</summary>
    [Theory]
    [InlineData(null, "")]
    [InlineData("{ nope", "")]
    [InlineData("[]", "")]
    [InlineData("""{ "id": "thief", "name": "Thief", "skills": {} }""", ", version")]
    [InlineData("""{ "version": 1, "id": "rogue", "name": "Thief", "skills": {} }""", ", id")]
    [InlineData("""{ "version": 1, "id": "thief", "skills": {} }""", ", name")]
    public void AMissingOrBrokenFileForOneOfTheFive_IsOneError_AndItsMobsAreNormal(string? file, string field)
    {
        var classes = Classes(("thief", file));

        var finding = Assert.Single(classes.Findings);
        Assert.Equal((ContentSeverity.Error, ContentLoader.BrokenMobClass), (finding.Severity, finding.Category));
        Assert.Equal($"mob-classes/thief.json{field}", finding.Location);
        foreach (var (_, mobs, findings) in LoadWithMistakes(Mob("Thief", 60), classes))
        {
            Assert.Empty(findings);
            Assert.Equal(EverythingAt60, Known(mobs.Single(mob => mob.Id == 3098)));
        }
    }

    [Fact]
    public void ANewClass_IsOneFile()
    {
        var classes = Classes(("shaman", ClassFile("shaman", """{ "dodge": "Level" }""")));

        Assert.Empty(classes.Findings);
        foreach (var (_, mobs, findings) in LoadWithMistakes(Mob("Shaman", 25), classes))
        {
            Assert.Empty(findings);
            Assert.Equal("dodge 25", Known(mobs.Single(mob => mob.Id == 3098)));
        }
    }

    /// <summary>Which file is read last must not decide what a mage knows.</summary>
    [Fact]
    public void TwoFilesForOneClass_AreAnErrorAtEach_AndNeitherIsUsed()
    {
        var classes = Classes(("magicuser", ClassFile("magicuser", """{ "kick": 100 }""")));

        Assert.All(classes.Findings, finding =>
            Assert.Equal((ContentSeverity.Error, ContentLoader.BrokenMobClass), (finding.Severity, finding.Category)));
        Assert.Equal(
            [
                ("mob-classes/magic-user.json", true), ("mob-classes/magicuser.json", true)
            ],
            classes.Findings.Select(finding => (finding.Location, finding.Message.StartsWith("is the same class as "))));
        foreach (var (_, mobs, findings) in LoadWithMistakes(Mob("MagicUser", 60), classes))
        {
            Assert.Empty(findings);
            Assert.Equal(EverythingAt60, Known(mobs.Single(mob => mob.Id == 3098)));
        }
    }

    /// <summary>As for skill and spell files: a link isn't followed, and a file of macOS's own is skipped.</summary>
    [Fact]
    public void ALinkIsOneError_AndADotFileIsSkipped()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // making links needs rights Windows doesn't give by default
        }

        Classes(("thief", null));
        var folder = Path.Combine(_content, "mob-classes");
        File.WriteAllText(Path.Combine(folder, "._warrior.json"), "not JSON");
        File.CreateSymbolicLink(Path.Combine(folder, "thief.json"), Path.Combine(Content, "mob-classes", "thief.json"));

        var finding = Assert.Single(ContentLoader.MobSkills(_content).Findings);

        Assert.Equal((ContentSeverity.Error, ContentLoader.BrokenMobClass), (finding.Severity, finding.Category));
        Assert.Equal(("mob-classes/thief.json", "is a link, which isn't followed"), (finding.Location, finding.Message));
    }

    // ===== The real content =====

    [Fact]
    public void EveryRealMob_LoadsWithoutAFinding_ButTheHorse()
    {
        var (_, mobs, _, _, findings) = ContentLoader.LoadFromZoneFiles(Zones, byLevel: ByLevel, mobSkills: Real);

        Assert.NotEmpty(mobs);
        var finding = Assert.Single(findings, finding => finding.Category is MobSkillBinder.UnknownSkill
            or MobSkillBinder.MalformedSkill or MobClasses.UnknownClass
            or MobAttackBinder.UnknownAttack or MobAttackBinder.MalformedAttack
            or MobTriggerBinder.UnknownTrigger or MobTriggerBinder.MalformedTrigger);
        Assert.Equal((ContentSeverity.Warning, MobClasses.UnknownClass), (finding.Severity, finding.Category));
        Assert.Contains($"mob {Horse} (", finding.Location);
        Assert.Contains("'Class_7'", finding.Message);
    }

    /// <summary>The files themselves, since the server skips inactive zones.</summary>
    [Fact]
    public void NoZoneFile_HasASkillByItsNumber_OrAnEmptyListOfSkills()
    {
        var old = new Regex("""
            "Skill_|"Attack_3[0-9][0-9]"|"Skills":\s*\[
            """);

        Assert.All(Directory.GetFiles(Zones, "zone_*.json"), file =>
            Assert.True(!old.IsMatch(File.ReadAllText(file)), Path.GetFileName(file)));
    }

    [Fact]
    public void EveryRealMobWithKickOrBashAmongItsTriggers_KnowsIt()
    {
        var uses = RealWorld.State.MobDefinitions.Values
            .SelectMany(mob => mob.Triggers.Select(trigger => (Mob: mob, trigger.Skill)))
            .Where(use => use.Skill.Value is 323 or 324)
            .ToList();

        Assert.NotEmpty(uses);
        Assert.All(uses, use => Assert.Contains(
            use.Mob.Skills, known => known.Ability.Equals(use.Skill) &&known.Proficiency > 0));
    }

    /// <summary>What a mob knows, by name.</summary>
    private static string Known(MobDefinition mob) => string.Join(", ", mob.Skills
        .Select(known => $"{(known.Ability is SkillId skill ? Real.Names.NameOf(skill) : "?")} {known.Proficiency}")
        .Order(StringComparer.Ordinal));

    /// <summary>The real classes and skills, with these files instead; null leaves the file out.</summary>
    private MobSkillContent Classes(params (string Id, string? File)[] changed)
    {
        SkillTree.Shipped().WriteTo(_content); // copies, since the reader doesn't follow links
        var folder = RealWorld.CopyMobClasses(_content);

        foreach (var (id, file) in changed)
        {
            var path = Path.Combine(folder, $"{id}.json");
            if (file is null)
            {
                File.Delete(path);
            }
            else
            {
                File.WriteAllText(path, file);
            }
        }

        return ContentLoader.MobSkills(_content);
    }

    private static string ClassFile(string id, string skills) =>
        $$"""{ "version": 1, "id": "{{id}}", "name": "Test", "skills": {{skills}} }""";

    /// <summary>The one mob, from a zone file and from content/mobs/mobs.json, neither with a finding.</summary>
    private MobDefinition[] LoadBothWays(string mob) =>
        LoadWithMistakes(mob, Real).Select(loaded =>
        {
            Assert.Empty(loaded.Findings);
            return loaded.Mobs.Single(one => one.Id == 3098);
        }).ToArray();

    /// <summary>That mob and a rat without mistakes, through both loaders.</summary>
    private (string File, IReadOnlyList<MobDefinition> Mobs, IReadOnlyList<ContentFinding> Findings)[] LoadWithMistakes(
        string mob, MobSkillContent mobSkills)
    {
        var folder = new ZoneFolder { MobSkills = mobSkills };
        _folders.Add(folder);
        folder.With([], [mob, Rat], []);
        var zones = ContentLoader.LoadFromZoneFiles(folder.Zones, byLevel: ByLevel, mobSkills: mobSkills);
        var standalone = folder.LoadStandaloneMobs(ByLevel, mob, Rat);
        return
        [
            (ZoneFolder.File, zones.Mobs, zones.Findings),
            ("mobs/mobs.json", standalone.Mobs, standalone.Findings)
        ];
    }

    private static string Mob(string? mobClass, int level, string? skills = null)
    {
        var rest = (mobClass is null ? "" : $", \"Class\": \"{mobClass}\"") + (skills is null ? "" : $", \"Skills\": {skills}");
        return $$"""
            { "Id": 3098, "Name": "troll", "ShortDescription": "a troll", "Level": {{level}} {{rest}} }
            """;
    }
}

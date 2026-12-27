using System.Text.Json;
using EliteMud.Application.World;
using EliteMud.Application.World.Validation;
using EliteMud.Game;
using EliteMud.Server;

namespace EliteMud.Tests.Server;

/// <summary>
/// A mob's triggers, read from its file (docs/intents/56-triggers.md): their order, the mistakes, and the real content.
/// </summary>
public sealed class MobTriggerContentTests : IDisposable
{
    private static readonly string Content = Path.Combine(RealWorld.RepositoryRoot, "content");
    private static readonly string Zones = Path.Combine(RealWorld.RepositoryRoot, "zones");
    private static readonly MobByLevel ByLevel = ContentLoader.MobsByLevel(Content);
    private static readonly MobSkillContent Skills = ContentLoader.MobSkills(Content);

    private const string Rat = """{ "Id": 3099, "Name": "rat", "ShortDescription": "a rat", "Level": 1 }""";

    private readonly ZoneFolder _zones = new() { MobSkills = Skills };

    public void Dispose() => _zones.Dispose();

    /// <summary>The file's order, not the alphabet's, and also a skill the game can't use as an attack yet.</summary>
    [Fact]
    public void Triggers_AreReadInTheFilesOrder()
    {
        foreach (var (_, mobs, findings) in Load("""{ "kick": 5, "bash": 100, "circle-around": 0 }"""))
        {
            Assert.Empty(findings);
            Assert.Equal(
                [new Trigger(new SkillId(323), 5), new Trigger(new SkillId(324), 100), new Trigger(new SkillId(372), 0)],
                Troll(mobs).Triggers);
        }
    }

    [Fact]
    public void AMobWithoutTriggers_HasNone()
    {
        foreach (var (_, mobs, findings) in Load(null))
        {
            Assert.Empty(findings);
            Assert.Empty(Troll(mobs).Triggers);
        }
    }

    // ===== Mistakes =====

    /// <summary>Each is one error at its file, mob and field; the other trigger, the mob and its zone load.</summary>
    [Theory]
    [InlineData("bahs", "12", MobTriggerBinder.UnknownTrigger, "'bahs' is not a skill (did you mean 'bash'?)")]
    [InlineData("Skill_324", "12", MobTriggerBinder.UnknownTrigger, "'Skill_324' is not a skill")]
    [InlineData("bash", "101", MobTriggerBinder.MalformedTrigger, "101 is not a chance from 0 to 100")]
    [InlineData("bash", "-1", MobTriggerBinder.MalformedTrigger, "-1 is not a chance from 0 to 100")]
    [InlineData("bash", "\"12\"", MobTriggerBinder.MalformedTrigger, "'12' is not a chance from 0 to 100")]
    [InlineData("bash", "null", MobTriggerBinder.MalformedTrigger, "null is not a chance from 0 to 100")]
    [InlineData("bash", "5.5", MobTriggerBinder.MalformedTrigger, "5.5 is not a chance from 0 to 100")]
    public void AMistake_IsAnErrorAtItsTrigger_AndOnlyThatOneIsLeftOut(
        string skill, string chance, string category, string message)
    {
        foreach (var (file, mobs, findings) in Load($$"""{ "{{skill}}": {{chance}}, "kick": 5 }"""))
        {
            Assert.Equal(
                new ContentFinding(
                    ContentSeverity.Error, category, $"{file}, mob 3098 (a troll), Triggers.{skill}", message),
                Assert.Single(findings));
            Assert.Equal([new Trigger(new SkillId(323), 5)], Troll(mobs).Triggers);
            Assert.Contains(mobs, mob => mob.Id == 3099);
        }

        Assert.Equal(1, ContentValidationReport.CountErrors(_zones.Validate()));
    }

    [Theory]
    [InlineData("""[ { "bash": 12 } ]""", "a list")]
    [InlineData("null", "null")]
    public void TriggersThatAreNotAnObject_AreOneError(string written, string shown)
    {
        foreach (var (file, mobs, findings) in Load(written))
        {
            Assert.Equal(
                new ContentFinding(ContentSeverity.Error, MobTriggerBinder.MalformedTrigger,
                    $"{file}, mob 3098 (a troll), Triggers",
                    $"{shown} is not an object of skills and chances, such as {{ \"bash\": 12 }}"),
                Assert.Single(findings));
            Assert.Empty(Troll(mobs).Triggers);
            Assert.Contains(mobs, mob => mob.Id == 3099);
        }
    }

    // ===== The real content =====

    /// <summary>The files themselves, since the server skips inactive zones.</summary>
    [Fact]
    public void TheZoneFiles_HaveNoSkillAmongTheirAttacks_AndOnlyTheFourSkillsAsTriggers()
    {
        var triggers = new List<Trigger>();
        foreach (var file in Directory.GetFiles(Zones, "zone_*.json"))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            if (!document.RootElement.TryGetProperty("Mobs", out var mobs) || mobs.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var mob in mobs.EnumerateArray())
            {
                var name = $"{Path.GetFileName(file)}, mob {mob.GetProperty("Id")}";
                if (mob.TryGetProperty("Attacks", out var attacks))
                {
                    Assert.All(attacks.EnumerateArray().ToList(),
                        attack => Assert.False(attack.TryGetProperty("Skill", out _), name));
                }

                if (mob.TryGetProperty("Triggers", out var written))
                {
                    var findings = new List<ContentFinding>();
                    triggers.AddRange(MobTriggerBinder.Bind(name, written, Skills.Names, findings));
                    Assert.Empty(findings);
                }
            }
        }

        Assert.Equal([323, 324, 345, 372], triggers.Select(trigger => trigger.Skill.Value).Distinct().Order());
    }

    private static MobDefinition Troll(IReadOnlyList<MobDefinition> mobs) => mobs.Single(mob => mob.Id == 3098);

    /// <summary>A troll with these triggers and a rat without mistakes, through both loaders.</summary>
    private (string File, IReadOnlyList<MobDefinition> Mobs, IReadOnlyList<ContentFinding> Findings)[] Load(
        string? triggers)
    {
        var written = triggers is null ? "" : $", \"Triggers\": {triggers}";
        var troll = $$"""{ "Id": 3098, "Name": "troll", "ShortDescription": "a troll", "Level": 30 {{written}} }""";
        _zones.With([], [troll, Rat], []);
        var zones = ContentLoader.LoadFromZoneFiles(_zones.Zones, byLevel: ByLevel, mobSkills: Skills);
        var standalone = _zones.LoadStandaloneMobs(ByLevel, troll, Rat);
        return
        [
            (ZoneFolder.File, zones.Mobs, zones.Findings),
            ("mobs/mobs.json", standalone.Mobs, standalone.Findings)
        ];
    }
}

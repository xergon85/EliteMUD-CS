using System.Text.Json.Nodes;
using EliteMud.Server;
using EliteMud.Tests.Spells;

namespace EliteMud.Tests.Skills;

/// <summary>
/// What an administrator types for skillset is one ability: two that share a number, name or slug, of one kind or both
/// and whatever their status, stop the server, and --validate names every file (docs/intents/40-skillset.md).
/// </summary>
public sealed class SkillsetAbilityClashTests : IDisposable
{
    private readonly SkillContent _content = new();

    public void Dispose() => _content.Dispose();

    public static TheoryData<bool, bool, string, string> Clashes()
    {
        var data = new TheoryData<bool, bool, string, string>();
        foreach (var skill in new[] { true, false })
        {
            foreach (var otherIsSkill in new[] { true, false })
            {
                foreach (var shared in new[] { "id", "name", "slug", "name of a slug", "slug of a name" })
                {
                    foreach (var status in new[] { "active", "planned", "disabled" })
                    {
                        data.Add(skill, otherIsSkill, shared, status);
                    }
                }
            }
        }

        return data;
    }

    /// <summary>
    /// Kick or bless is given what second attack or magic missile has: both files are named, and startup stops before
    /// there is a database, let alone a port to connect to. Given its own back, the server starts.
    /// </summary>
    [Theory]
    [MemberData(nameof(Clashes))]
    public void TwoAbilitiesThatShare_StopTheServer_AndAreBothTold(
        bool skill, bool otherIsSkill, string shared, string status)
    {
        var (skills, spells) = (SkillTree.Shipped(), SpellTree.Shipped());
        var changed = skill ? skills.Skill(323) : spells.Spell(3);
        var other = otherIsSkill ? skills.Skill(304) : spells.Spell(32);
        var changedFile = skill ? skills.FileOf(323) : spells.FileOf(3);
        var otherFile = otherIsSkill ? skills.FileOf(304) : spells.FileOf(32);
        if (status == "planned")
        {
            foreach (var field in changed.Select(field => field.Key).ToList()
                         .Except(["version", "id", "slug", "name", "status"]))
            {
                changed.Remove(field);
            }
        }

        changed["status"] = status;
        // So a name can be another's slug, or a slug another's name, and nothing else is shared
        var taught = other["slug"]!.DeepClone();
        other["name"] = "First Fixture";
        other["slug"] = "other-fixture";
        var (field1, field2) = shared switch
        {
            "name of a slug" => ("name", "slug"),
            "slug of a name" => ("slug", "name"),
            _ => (shared, shared)
        };
        if (field1 == "slug")
        {
            other["name"] = "fixture";
            other["slug"] = field2 == "slug" ? "shared-fixture" : "other-fixture";
        }

        var own = changed[field1]!.DeepClone();
        changed[field1] = field1 == "name"
            ? ((string)other[field2]!).ToUpperInvariant()
            : other[field2]!.DeepClone();

        var content = _content.Folder(skills, zones: false, spells: spells);
        var output = new StringWriter();
        Assert.True(ServerBootstrap.ValidateContent(content, output) > 0);
        var told = output.ToString().Split(Environment.NewLine)
            .Where(line => line.StartsWith("Error\tAbilities clash\t")).ToList();
        Assert.Equal(2, told.Count);
        Assert.Single(told, line => line.Contains($"\t{changedFile}, {field1} (") && line.Contains($"as at {otherFile};"));
        Assert.Single(told, line => line.Contains($"\t{otherFile}, {field2} (") && line.Contains($"as at {changedFile};"));

        var stopped = Assert.Throws<ContentConfigurationException>(() => ServerBootstrap.CreateServer(0, content));
        Assert.Contains(changedFile, stopped.Message);
        Assert.Contains(otherFile, stopped.Message);
        Assert.False(File.Exists(Path.Combine(content, "..", "elitemud.db")));

        changed[field1] = own;
        other["slug"] = taught; // the class files name it by that
        var corrected = ServerBootstrap.BuildRules(_content.Folder(skills, zones: false, spells: spells));
        Assert.Empty(corrected.AbilityClashes);
        ServerBootstrap.StopOnBrokenRules(corrected);
    }

    [Fact]
    public void OnceCorrected_TheServerStarts()
    {
        var skills = SkillTree.Shipped();
        skills.Add("shield.json", Planned(900, "shield", "BLESS"));
        Assert.Throws<ContentConfigurationException>(
            () => ServerBootstrap.CreateServer(0, _content.Folder(skills, zones: false)));

        skills.Skill(900)["name"] = "shield"; // its own slug, which is no clash
        var content = _content.Folder(skills, zones: false);
        ServerBootstrap.CreateServer(0, content);

        Assert.True(File.Exists(Path.Combine(content, "..", "elitemud.db")));
    }

    /// <summary>Three of one name, of both kinds: each names the two others.</summary>
    [Fact]
    public void EveryFileThatShares_IsTold()
    {
        var (skills, spells) = (SkillTree.Shipped(), SpellTree.Shipped());
        skills.Add("one.json", Planned(900, "one", "Shield"));
        skills.Add("two.json", Planned(901, "two", "shield"));
        spells.Add("three.json", Planned(902, "shield", "three"));

        var clashes = ServerBootstrap.BuildRules(_content.Folder(skills, zones: false, spells: spells)).AbilityClashes;

        Assert.Equal(
            [
                ("rules/skills/one.json, name (skill 900 'Shield')",
                    "is 'Shield', as at rules/skills/two.json, rules/spells/three.json"),
                ("rules/skills/two.json, name (skill 901 'shield')",
                    "is 'shield', as at rules/skills/one.json, rules/spells/three.json"),
                ("rules/spells/three.json, slug (spell 902 'three')",
                    "is 'shield', as at rules/skills/one.json, rules/skills/two.json")
            ],
            clashes.Select(clash => (clash.Location, clash.Message.Split(';')[0])));
    }

    private static JsonObject Planned(int id, string slug, string name) =>
        new() { ["version"] = 1, ["id"] = id, ["slug"] = slug, ["name"] = name, ["status"] = "planned" };
}

using System.Text.Json.Nodes;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;

namespace EliteMud.Tests.Skills;

/// <summary>
/// What each shipped class teaches is in its own file, and a skill's or spell's file says nothing of classes
/// (docs/intents/67-class-says-what-it-teaches.md).
/// </summary>
public sealed class ClassListTests
{
    private static readonly string Content = Path.Combine(RealWorld.RepositoryRoot, "content");

    /// <summary>
    /// The rows the skill and spell files had before they moved, each "slug minLevel maxProficiency practiceFactor".
    /// </summary>
    private static readonly SortedDictionary<string, (string[] Skills, string[] Spells)> Moved =
        new(StringComparer.Ordinal)
        {
            ["assassin"] = (["backstab 1 95 10", "dodge 12 95 10", "dual-wield 15 95 10", "fourth-attack 18 95 10",
                "kick 9 95 10", "second-attack 6 95 10", "third-attack 12 95 10"], []),
            ["bard"] = (["backstab 1 95 10", "dodge 45 95 10"], []),
            ["cavalier"] = (["bash 6 95 10", "dual-wield 15 95 10", "fourth-attack 18 95 10", "kick 1 95 10",
                "parry 18 95 10", "rescue 1 95 10", "second-attack 6 95 10", "third-attack 12 95 10"], []),
            ["cleric"] = (["rescue 1 95 10"],
                ["armor 1 95 5", "bless 3 95 6", "cure-critic 8 95 8", "cure-light 1 95 5"]),
            ["druid"] = ([], ["bless 5 90 7", "cure-critic 8 95 8", "cure-light 1 95 5"]),
            ["illusionist"] = ([], ["gravity-focus 95 95 1"]),
            ["knight"] = (["bash 6 95 10", "dual-wield 15 95 10", "fourth-attack 18 95 10", "kick 1 95 10",
                "parry 15 95 10", "rescue 1 95 10", "second-attack 6 95 10", "third-attack 12 95 10"], []),
            ["magic-user"] = ([], ["armor 1 95 5", "burning-hands 5 95 8", "gravity-focus 90 85 2",
                "lightning-bolt 10 95 10", "magic-missile 1 95 5"]),
            ["mariner"] = ([], []),
            ["monk"] = (["dodge 30 95 10", "dual-wield 15 95 10", "fourth-attack 18 95 10", "kick 1 95 10",
                "second-attack 6 95 10", "third-attack 12 95 10"], []),
            ["ninja"] = (["backstab 5 95 10", "dodge 12 95 10", "dual-wield 15 95 10", "fourth-attack 18 95 10",
                "kick 9 95 10", "second-attack 6 95 10", "third-attack 12 95 10"], []),
            ["paladin"] = (["bash 12 95 10", "dual-wield 15 95 10", "fourth-attack 18 95 10", "kick 1 95 10",
                "parry 18 95 10", "rescue 1 95 10", "second-attack 6 95 10", "third-attack 12 95 10"], []),
            ["psionicist"] = ([], ["gravity-focus 85 75 1", "mind-jab 1 95 3"]),
            ["ranger"] = (["bash 18 95 10", "dodge 15 95 10", "dual-wield 15 95 10", "fourth-attack 18 95 10",
                "kick 1 95 10", "parry 30 95 10", "rescue 1 95 10", "second-attack 6 95 10", "third-attack 12 95 10",
                "track 1 95 8"], []),
            ["thief"] = (["backstab 1 95 10", "dodge 15 95 10", "dual-wield 15 95 10", "kick 18 95 10"], []),
            ["warrior"] = (["bash 12 95 10", "dual-wield 15 95 10", "fourth-attack 18 95 10", "kick 1 95 10",
                "parry 15 95 10", "rescue 1 95 10", "second-attack 6 95 10", "third-attack 12 95 10"], []),
            ["wizard"] = ([], ["armor 1 95 5", "burning-hands 5 95 8", "gravity-focus 85 95 2",
                "lightning-bolt 10 95 10", "magic-missile 1 95 5"])
        };

    /// <summary>The 69 skill rows and 20 spell rows, no more and no fewer, each class's sorted by slug.</summary>
    [Fact]
    public void TheClassFiles_HaveEveryRow_WithItsNumbers()
    {
        var files = Directory.GetFiles(Path.Combine(Content, "classes"), "*.json")
            .ToDictionary(file => Path.GetFileNameWithoutExtension(file),
                file => JsonNode.Parse(File.ReadAllText(file))!["training"]!);

        Assert.Equal(69, Moved.Values.Sum(rows => rows.Skills.Length));
        Assert.Equal(20, Moved.Values.Sum(rows => rows.Spells.Length));
        Assert.Equal(Moved.Keys, files.Keys.Order(StringComparer.Ordinal));
        Assert.All(Moved, expected =>
        {
            Assert.Equal(expected.Value.Skills, Rows(files[expected.Key], "skills", "skill"));
            Assert.Equal(expected.Value.Spells, Rows(files[expected.Key], "spells", "spell"));
        });
    }

    /// <summary>The game reads the same rows, each naming its skill or spell; the mariner learns nothing yet.</summary>
    [Fact]
    public void TheGame_ReadsWhatTheFilesSay()
    {
        var rules = ServerBootstrap.BuildRules(Content);

        Assert.Empty(rules.LoadErrors);
        Assert.Empty(rules.Rules.Classes["mariner"].Training);
        Assert.All(Moved, expected => Assert.Equal<Taught>(
            [
                .. expected.Value.Skills.Select(row => Read(row, slug =>
                    rules.SkillFile.Catalog.TryResolve(slug, out var id) ? id : throw new KeyNotFoundException(slug))),
                .. expected.Value.Spells.Select(row => Read(row, slug =>
                    rules.SpellFile.Catalog.TryResolve(slug, out var id) ? id : throw new KeyNotFoundException(slug)))
            ],
            rules.Rules.Classes[expected.Key].Training));
    }

    [Fact]
    public void NoSkillOrSpellFile_SaysWhoLearnsIt()
    {
        Assert.All(SkillTree.Shipped().Skills.Concat(SpellTree.Shipped().Spells), file =>
        {
            Assert.False(file.Value.ContainsKey("classRestrictions"), file.Key);
            Assert.False(file.Value.ContainsKey("minimumLevel"), file.Key);
        });
    }

    private static IEnumerable<string> Rows(JsonNode training, string list, string field) => training[list]!.AsArray()
        .Select(row => $"{row![field]} {row["minLevel"]} {row["maxProficiency"]} {row["practiceFactor"]}");

    private static Taught Read(string row, Func<string, AbilityId> named)
    {
        var parts = row.Split(' ');
        return new Taught(named(parts[0]), int.Parse(parts[1]), int.Parse(parts[2]), int.Parse(parts[3]));
    }
}

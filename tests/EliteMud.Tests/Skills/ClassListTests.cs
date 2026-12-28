using System.Text.Json.Nodes;
using EliteMud.Tests.Spells;

namespace EliteMud.Tests.Skills;

/// <summary>
/// A shipped skill or spell lists only the classes that can learn it: one that isn't listed can't
/// (docs/intents/62-skillset-usage-and-class-lists.md).
/// </summary>
public sealed class ClassListTests
{
    [Fact]
    public void EveryClassListed_CanLearnIt()
    {
        var skills = Rows(SkillTree.Root, SkillTree.Shipped().Skills).ToList();
        var spells = Rows(SpellTree.Root, SpellTree.Shipped().Spells).ToList();

        var cannotLearn = skills.Concat(spells)
            .Where(listed => (int?)listed.Row["minLevel"] is not > 0 || (int?)listed.Row["maxProficiency"] is not > 0)
            .Select(listed => $"{listed.File}: {listed.Row["class"]}");

        Assert.Empty(cannotLearn);
        Assert.Equal((69, 20), (skills.Count, spells.Count));
    }

    /// <summary>Each class listed in the files, with the file it is in.</summary>
    private static IEnumerable<(string File, JsonNode Row)> Rows(string root, IReadOnlyDictionary<string, JsonObject> files)
    {
        foreach (var (path, file) in files)
        {
            foreach (var row in file["classRestrictions"]?.AsArray() ?? new JsonArray())
            {
                yield return ($"{root}/{path}", row!);
            }
        }
    }
}

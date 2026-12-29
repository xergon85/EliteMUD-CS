using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;

namespace EliteMud.Tests.Skills;

public sealed class LegacyAbilityInventoryTests
{
    // Reviewed against the C name tables and spells.h. The snapshot contains identities only.
    private static readonly string Content = Path.Combine(RealWorld.RepositoryRoot, "content");
    private static readonly string Snapshot = Path.Combine(RealWorld.RepositoryRoot, "tests", "EliteMud.Tests",
        "Skills", "legacy-ability-identities.tsv");

    [Fact]
    public void ShippedCatalogMatchesTheLegacyIdentityInventory()
    {
        Assert.Empty(InventoryDifferences(ServerBootstrap.BuildRules(Content)));
    }

    [Fact]
    public void ReplacingAnIdReportsBothDifferencesDespiteEqualCounts()
    {
        using var content = new SkillContent();
        var skills = SkillTree.Shipped();
        skills.Skill(334)["id"] = 999;
        var differences = InventoryDifferences(ServerBootstrap.BuildRules(content.Folder(skills)));

        Assert.Equal(["Missing skill 334 (hunt, hunt)", "Unexpected skill 999 (hunt, hunt)"], differences);
    }

    [Fact]
    public void SwappingTwoNamesReportsBothAffectedIds()
    {
        using var content = new SpellContent();
        var spells = SpellTree.Shipped();
        spells.Spell(14)["name"] = "disintegrate";
        spells.Spell(102)["name"] = "cure blind";
        var differences = InventoryDifferences(ServerBootstrap.BuildRules(content.Folder(spells)));

        Assert.Equal([
            "Spell 14 expected (cure blind, cure-blind), found (disintegrate, cure-blind)",
            "Spell 102 expected (disintegrate, disintegrate), found (cure blind, disintegrate)"
        ], differences);
    }

    [Fact]
    public void ShippedRulesProvideStartingSkillIdentitiesAndKeepTheExistingAvailability()
    {
        var rules = ServerBootstrap.BuildRules(Content);
        ServerBootstrap.StopOnBrokenRules(rules);
        Assert.Empty(rules.SkillFindings);
        Assert.Empty(rules.SpellFindings);
        using var output = new StringWriter();
        Assert.True(ServerBootstrap.ValidateContent(Content, output) == 0, output.ToString());

        (string Slug, int Id)[] startingSkills =
        [
            ("swim", 308), ("sneak", 312), ("hide", 313), ("steal", 314),
            ("backstab", 315), ("pick-lock", 316), ("hunt", 334)
        ];

        var catalog = rules.Skills.Catalog;
        foreach (var (slug, id) in startingSkills)
        {
            Assert.True(catalog.TryResolve(slug, out var skill), slug);
            Assert.Equal(id, skill.Value);
            Assert.Equal(slug, catalog.SlugOf(skill));
        }

        Assert.True(catalog.TryResolve("track", out var track));
        Assert.Equal(333, track.Value);

        int[] playableSkills = [304, 315, 317, 318, 323, 324, 325, 326, 327, 328, 333, 345, 363, 372, 377, 384, 385];
        Assert.Equal(playableSkills, catalog.Entries.Where(entry => rules.SkillRegistry.IsAvailable(entry.Id))
            .Select(entry => entry.Id.Value).Order());
        foreach (var skill in catalog.Entries.Where(entry => !playableSkills.Contains(entry.Id.Value)))
        {
            Assert.Equal(AbilityStatus.Planned, skill.Status);
            Assert.False(rules.SkillRegistry.TryGetActiveSkill(skill.Id, out _));
            Assert.False(rules.SkillRegistry.TryGetPassiveSkill(skill.Id, out _));
        }

        Assert.Equal(71,catalog.Entries.Count(entry => entry.Status == AbilityStatus.Planned));
        Assert.Equal(102, rules.Spells.Catalog.Entries.Count(entry => entry.Status == AbilityStatus.Planned));
        Assert.Equal(17,catalog.Entries.Count(entry => entry.Status == AbilityStatus.Active));
        Assert.Equal(9, rules.Spells.Catalog.Entries.Count(entry => entry.Status == AbilityStatus.Active));
        Assert.Equal(new[] { 1, 3, 5, 15, 16, 30, 32, 79, 90 },
            rules.SpellRegistry.GetAllSpells().Select(spell => spell.Id.Value).Order());
    }

    private static IReadOnlyList<string> InventoryDifferences(ServerBootstrap.LoadedRules rules)
    {
        var expected = File.ReadLines(Snapshot).Select(line => line.Split('\t'))
            .ToDictionary(fields => (Kind: fields[0], Id: int.Parse(fields[1])), fields => (fields[2], fields[3]));
        var actual = rules.Spells.Catalog.Entries.Select(spell => ((Kind: "spell", Id: spell.Id.Value), (spell.Name, spell.Slug)))
            .Concat(rules.Skills.Catalog.Entries.Select(skill => ((Kind: "skill", Id: skill.Id.Value), (skill.Name, skill.Slug))))
            .ToDictionary(entry => entry.Item1, entry => entry.Item2);

        var differences = new List<string>();
        foreach (var key in expected.Keys.Union(actual.Keys).Order())
        {
            if (!expected.TryGetValue(key, out var wanted))
            {
                differences.Add($"Unexpected {key.Kind} {key.Id} {actual[key]}");
            }
            else if (!actual.TryGetValue(key, out var found))
            {
                differences.Add($"Missing {key.Kind} {key.Id} {wanted}");
            }
            else if (wanted != found)
            {
                var kind = char.ToUpperInvariant(key.Kind[0]) + key.Kind[1..];
                differences.Add($"{kind} {key.Id} expected {wanted}, found {found}");
            }
        }

        return differences;
    }
}

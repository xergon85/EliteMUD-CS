using EliteMud.Application.Spells;

namespace EliteMud.Tests.Spells;

/// <summary>What a registry tells of the spells it can't cast: its findings, the only way it tells them.</summary>
internal static class SpellRegistryFindings
{
    /// <summary>Each reason a spell can't be cast, with the spell's id, in the order found.</summary>
    public static IReadOnlyList<(int? Id, string Why)> Refusals(this SpellRegistry registry) => registry.Findings
        .Select(finding =>
        {
            Assert.Equal(SpellFinding.CantBeCast, finding.Category);
            return (finding.Id, finding.Message);
        })
        .ToList();
}

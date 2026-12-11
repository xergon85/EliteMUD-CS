using System.Text.Json;
using ArchUnitNET.Domain;
using ArchUnitNET.Domain.Dependencies;
using ArchUnitNET.Loader;
using EliteMud.Application.Combat;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Architecture;

/// <summary>
/// Damage takes an <see cref="Attack"/>, so nobody can be hurt without the attack rules being asked.
/// </summary>
public sealed class AttackRuleTests
{
    /// <summary>
    /// The methods that dealt damage without an <see cref="Attack"/> when the rule was added. The list may only shrink:
    /// remove a method when it no longer does, and never add one. It is per method name, so it doesn't notice one more
    /// call in a method that is already on it.
    /// </summary>
    private static readonly string KnownViolations = Path.Combine(
        RealWorld.RepositoryRoot, "tests", "EliteMud.Tests", "Architecture", "damage-without-attack.json");

    [Fact]
    public void Damage_TakesAnAttack()
    {
        var code = new ArchLoader()
            .LoadAssemblies(typeof(CombatDamage).Assembly, typeof(ConnectionContext).Assembly, typeof(ICombatant).Assembly)
            .Build();
        var withoutAttack = code.Classes.Single(type => type.FullName == typeof(CombatDamage).FullName)
            .Members.OfType<MethodMember>()
            .Single(method => method.Name.StartsWith($"{nameof(CombatDamage.Apply)}({typeof(ICombatant).FullName},"));

        var violations = withoutAttack.MemberBackwardsDependencies.OfType<MethodCallDependency>()
            .Where(call => call.Origin.FullName != typeof(CombatDamage).FullName)
            .Select(call => $"{call.Origin.FullName}.{call.OriginMember.Name.Split('(')[0]}")
            .Distinct()
            .ToList();

        var known = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(KnownViolations))!;
        var added = violations.Except(known).ToList();
        var gone = known.Except(violations).ToList();
        Assert.True(added.Count == 0,
            $"Deals damage without an Attack, get one from Attack.Start instead: {string.Join(", ", added)}");
        Assert.True(gone.Count == 0,
            $"No longer deals damage without an Attack, remove from {KnownViolations}: {string.Join(", ", gone)}");
    }
}

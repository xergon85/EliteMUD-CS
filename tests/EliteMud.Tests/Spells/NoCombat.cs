using EliteMud.Application.Combat;

namespace EliteMud.Tests.Spells;

/// <summary>For spells a test binds but doesn't hurt anyone with: there is no world to fight in.</summary>
internal static class NoCombat
{
    public static CombatDamage Here() => throw new InvalidOperationException("This test hurts nobody.");
}

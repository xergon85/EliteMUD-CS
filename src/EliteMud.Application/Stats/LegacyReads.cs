using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Stats;

/// <summary>
/// The existing reads an <see cref="IAdaptedStat"/> may take its value from, worked out by <see cref="EffectiveStats"/>
/// by location code. None of them reads a stat by its type, so an adapted stat can't depend on one the generator
/// doesn't see. They go once these become stats of their own.
/// </summary>
public sealed class LegacyReads
{
    private readonly EffectiveStats _stats;

    internal LegacyReads(EffectiveStats stats)
    {
        _stats = stats;
    }

    public int Intelligence(ICombatant combatant) => _stats.ByLocation(combatant, AffectLocation.Intelligence);

    public int Wisdom(ICombatant combatant) => _stats.ByLocation(combatant, AffectLocation.Wisdom);

    public int StrengthAdd(ICombatant combatant) => _stats.StrengthAdd(combatant);
}

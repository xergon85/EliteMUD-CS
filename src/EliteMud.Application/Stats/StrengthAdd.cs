using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Stats;

/// <summary>Exceptional strength (18/xx), as <see cref="EffectiveStats.StrengthAdd"/> reads it.</summary>
public sealed partial class StrengthAdd : IAdaptedStat
{
    public static string Key => "strength_add";

    public static int Read(EffectiveStats stats, ICombatant combatant) => stats.StrengthAdd(combatant);
}

using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Stats;

/// <summary>Intelligence, as <see cref="EffectiveStats.Get"/> reads it.</summary>
public sealed partial class Intelligence : IAdaptedStat
{
    public static string Key => "intelligence";

    public static int Read(EffectiveStats stats, ICombatant combatant) =>
        stats.Get(combatant, AffectLocation.Intelligence);
}

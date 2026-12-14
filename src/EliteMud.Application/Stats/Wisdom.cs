using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Stats;

/// <summary>Wisdom, as <see cref="EffectiveStats.Get"/> reads it.</summary>
public sealed partial class Wisdom : IAdaptedStat
{
    public static string Key => "wisdom";

    public static int Read(EffectiveStats stats, ICombatant combatant) => stats.Get(combatant, AffectLocation.Wisdom);
}

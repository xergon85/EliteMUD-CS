using EliteMud.Game;

namespace EliteMud.Application.Stats;

/// <summary>Wisdom, as <see cref="LegacyReads"/> reads it.</summary>
public sealed partial class Wisdom : IAdaptedStat
{
    public static string Key => "wisdom";

    public static int Read(LegacyReads legacy, ICombatant combatant) => legacy.Wisdom(combatant);
}

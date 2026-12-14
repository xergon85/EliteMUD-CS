using EliteMud.Game;

namespace EliteMud.Application.Stats;

/// <summary>Intelligence, as <see cref="LegacyReads"/> reads it.</summary>
public sealed partial class Intelligence : IAdaptedStat
{
    public static string Key => "intelligence";

    public static int Read(LegacyReads legacy, ICombatant combatant) => legacy.Intelligence(combatant);
}

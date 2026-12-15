using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Stats;

/// <summary>
/// The most movement points a character can have, at least 0; a mob's start at 0. Changing it leaves their current
/// movement as it is.
/// </summary>
public sealed partial class MaxMovement : IModifiableStat
{
    public static string Key => "max_movement";

    public static int Base(PlayerState player) => player.MaxMovement;

    public static int Base(MobInstance mob) => 0;

    public static int Limit(int value, ICombatant combatant, RulesContent rules) => Math.Max(0, value);
}

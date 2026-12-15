using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Stats;

/// <summary>
/// The most hit points a character can have, at least 1. Changing it leaves their current hit points as they are.
/// </summary>
public sealed partial class MaxHit : IModifiableStat
{
    public static string Key => "max_hit";

    public static int Base(PlayerState player) => player.MaxHitPoints;

    public static int Base(MobInstance mob) => mob.Definition.MaxHitPoints;

    public static int Limit(int value, ICombatant combatant, RulesContent rules) => Math.Max(1, value);
}

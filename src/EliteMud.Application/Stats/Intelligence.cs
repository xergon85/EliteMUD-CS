using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Stats;

/// <summary>Intelligence, between 0 and the race's maximum: 25 for a mob or an unknown race (legacy stat_check, handler.c:219).</summary>
public sealed partial class Intelligence : IModifiableStat
{
    public static string Key => "intelligence";

    public static int Base(PlayerState player) => player.Intelligence;

    public static int Base(MobInstance mob) => mob.Definition.Stats.Intelligence;

    public static int Limit(int value, ICombatant combatant, RulesContent rules) =>
        Math.Clamp(value, 0, EffectiveStats.AbilityMax(combatant, rules, max => max.Intelligence));
}

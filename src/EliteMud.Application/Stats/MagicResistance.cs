using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Stats;

/// <summary>
/// The percent chance a spell is resisted, with no limit of its own: only the roll counts it as at most 85
/// (<see cref="EffectiveStats.MagicResists"/>). A player's starts at 0; a mob's is its own, from its R line
/// (db.c:1688), else 0 (db.c:1669).
/// </summary>
public sealed partial class MagicResistance : IModifiableStat
{
    public static string Key => "magic_resistance";

    public static int Base(PlayerState player) => 0;

    public static int Base(MobInstance mob) => mob.Definition.Saves?.MagicResistance ?? 0;

    public static int Limit(int value, ICombatant combatant, RulesContent rules) => value;
}

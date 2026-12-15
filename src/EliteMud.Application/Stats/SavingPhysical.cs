using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Stats;

/// <summary>
/// The save against physical harm, a percent chance, higher is better, with no limit. A player's starts at 0 (legacy db.c:3191); a mob's is its
/// own, from its R line (db.c:1688), else level / 2 (db.c:1669).
/// </summary>
public sealed partial class SavingPhysical : IModifiableStat
{
    public static string Key => "saving_physical";

    public static int Base(PlayerState player) => 0;

    public static int Base(MobInstance mob) => mob.Definition.Saves?.Physical ?? mob.Level / 2;

    public static int Limit(int value, ICombatant combatant, RulesContent rules) => value;
}

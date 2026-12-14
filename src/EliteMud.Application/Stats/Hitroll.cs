using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Stats;

/// <summary>What a character adds to their to-hit rolls (legacy GET_HITROLL), without limits.</summary>
public sealed partial class Hitroll : IModifiableStat
{
    public static string Key => "hitroll";

    public static AffectLocation Location => AffectLocation.Hitroll;

    public static int Base(PlayerState player) => player.Hitroll;

    public static int Base(MobInstance mob) => mob.Definition.Combat?.Hitroll ?? 0;

    public static int Limit(int value, ICombatant combatant, RulesContent rules) => value;
}

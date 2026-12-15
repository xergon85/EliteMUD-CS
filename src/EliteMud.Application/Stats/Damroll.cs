using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Stats;

/// <summary>What a character adds to their melee damage (legacy GET_DAMROLL), without limits.</summary>
public sealed partial class Damroll : IModifiableStat
{
    public static string Key => "damroll";

    public static int Base(PlayerState player) => player.Damroll;

    public static int Base(MobInstance mob) => mob.Definition.Combat?.Damroll ?? 0;

    public static int Limit(int value, ICombatant combatant, RulesContent rules) => value;
}

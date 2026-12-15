using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Stats;

/// <summary>
/// The most mana a character can have, at least 0; a mob's starts at 0. Changing it leaves their current mana as it is.
/// </summary>
public sealed partial class MaxMana : IModifiableStat
{
    public static string Key => "max_mana";

    public static int Base(PlayerState player) => player.MaxMana;

    public static int Base(MobInstance mob) => 0;

    public static int Limit(int value, ICombatant combatant, RulesContent rules) => Math.Max(0, value);
}

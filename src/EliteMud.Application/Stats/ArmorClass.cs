using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Stats;

/// <summary>
/// Armor class, lower is better, without limits. Gear and spells both change it: body armor by its rating times its
/// slot's factor, enchanted items by a flat amount, the Armor spell by its own.
/// </summary>
public sealed partial class ArmorClass : IModifiableStat
{
    public static string Key => "armor_class";

    public static int Base(PlayerState player) => player.ArmorClass;

    public static int Base(MobInstance mob) => mob.Definition.ArmorClass;

    public static int Limit(int value, ICombatant combatant, RulesContent rules) => value;
}

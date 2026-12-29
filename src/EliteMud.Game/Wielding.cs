namespace EliteMud.Game;

/// <summary>What someone wields, whether it takes one hand or both.</summary>
public static class Wielding
{
    /// <summary>The item they wield, or null for empty hands. It needn't be a weapon.</summary>
    public static ObjectInstance? Wielded(this ICombatant combatant) =>
        combatant.WieldedSlot() is { } slot ? combatant.Equipment[slot] : null;

    /// <summary>Where that item is, or null for empty hands.</summary>
    public static EquipmentSlot? WieldedSlot(this ICombatant combatant) =>
        combatant.Equipment.ContainsKey(EquipmentSlot.Wield) ? EquipmentSlot.Wield
        : combatant.Equipment.ContainsKey(EquipmentSlot.BothHands) ? EquipmentSlot.BothHands
        : null;

    /// <summary>The same if it is a weapon, otherwise null.</summary>
    public static ObjectInstance? WieldedWeapon(this ICombatant combatant) =>
        combatant.Wielded() is { } wielded && wielded.IsWeapon() ? wielded : null;

    /// <summary>Legacy ITEM_WEAPON or ITEM_FIREWEAPON.</summary>
    public static bool IsWeapon(this ObjectInstance item) => item.Definition.Type is "Weapon" or "FireWeapon";
}

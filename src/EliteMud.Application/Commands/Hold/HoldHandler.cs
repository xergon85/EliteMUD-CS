using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Commands.Hold;

/// <param name="Refusal">Why it is refused; null when it is held</param>
public sealed record HoldResult(bool Success, Answer? Refusal, ObjectDefinition? Object = null);

public sealed class HoldHandler
{
    private readonly IWorldState _worldState;
    private readonly Things _things;

    public HoldHandler(IWorldState worldState, Things things)
    {
        _worldState = worldState;
        _things = things;
    }

    public HoldResult Handle(PlayerState player, string target)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            return new HoldResult(false, new Answer("Hold what?"));
        }

        // Seen or not. Legacy: do_grab, act.obj2.c:879-926
        var obj = ThingName.Parse(target)?.OneIn(_things.Around(player).Carried);

        if (obj == null)
        {
            return new HoldResult(false, new Answer("You don't have that."));
        }

        // Legacy EliteMUD behavior (see act.obj2.c:do_grab and perform_wear):
        // The 'hold' command accepts items based on their wear flags:
        // - Light objects (Type==ITEM_LIGHT) → WEAR_LIGHT slot (requires only ITEM_TAKE)
        // - Items with Hold OR Wield flag → HOLD slot (legacy: wear_bitvectors[HOLD] = ITEM_HOLD | ITEM_WIELD)
        // - Exception: Two-handed weapons (WieldTwoHanded) cannot be held, must be wielded
        //
        // Note: One-handed weapons CAN be held and go to the HOLD slot (not WIELD slot)
        EquipmentSlot slot;
        
        if (obj.Definition.Type == "Light")
        {
            // Light objects only need Take flag (legacy: wear_bitvectors[WEAR_LIGHT] = ITEM_TAKE)
            if (!obj.Definition.WearSlots.Contains("Take"))
            {
                return new HoldResult(false, new Answer("$p cannot be held.", obj.Definition));
            }
            slot = EquipmentSlot.Light;
        }
        else if (obj.Definition.WearSlots.Contains("WieldTwoHanded") || 
                 obj.Definition.WearSlots.Contains("BothHands"))
        {
            // Legacy act.obj2.c:692-695 - two-handed weapons cannot be held
            return new HoldResult(false, new Answer("You can't hold $p, wield it instead.", obj.Definition));
        }
        else if (obj.Definition.WearSlots.Contains("Hold") || 
                 obj.Definition.WearSlots.Contains("Wield"))
        {
            // Items with Hold OR Wield flag go to Hold slot
            // Legacy: wear_bitvectors[HOLD] = ITEM_HOLD | ITEM_WIELD
            slot = EquipmentSlot.Hold;
        }
        else
        {
            // Item cannot be held
            return new HoldResult(false, new Answer("$p cannot be held.", obj.Definition));
        }

        // Check if slot is already occupied (legacy: act.obj2.c:680-683)
        // If occupied, show "You're already holding $p." or "You're already using $p as light source."
        var equipment = player.Equipment;
        if (equipment.TryGetValue(slot, out var alreadyEquipped))
        {
            // Legacy act.obj2.c:647-665 - already_wearing[] array
            return new HoldResult(false, new Answer(
                alreadyEquipped.Definition.Type == "Light"
                    ? "You're already using $p as light source."
                    : "You're already holding $p.",
                alreadyEquipped.Definition));
        }

        // Check if wielding a two-handed weapon (legacy: act.obj2.c:696-700)
        // If wielding a two-handed weapon, cannot hold anything
        if (slot == EquipmentSlot.Hold && equipment.TryGetValue(EquipmentSlot.Wield, out var wieldedItem))
        {
            if (wieldedItem.Definition.WearSlots.Contains("WieldTwoHanded") ||
                wieldedItem.Definition.WearSlots.Contains("BothHands"))
            {
                return new HoldResult(false, new Answer("Both hands are already full."));
            }
        }

        // Try to equip the object
        if (_worldState.EquipObject(player, obj.InstanceId, slot))
        {
            return new HoldResult(true, null, obj.Definition);
        }
        else
        {
            // This shouldn't happen since we checked above, but handle gracefully
            return new HoldResult(false, new Answer("You can't hold that right now."));
        }
    }
}

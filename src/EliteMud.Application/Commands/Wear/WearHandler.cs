using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Commands.Wear;

/// <param name="Refusal">Why it is refused; null when something is worn</param>
public sealed record WearResult(
    bool Success, Answer? Refusal, ObjectDefinition? Object = null, List<ObjectDefinition>? Objects = null);

public sealed class WearHandler
{
    private readonly IWorldState _worldState;
    private readonly Things _things;

    public WearHandler(IWorldState worldState, Things things)
    {
        _worldState = worldState;
        _things = things;
    }

    public WearResult Handle(PlayerState player, string target)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            return new WearResult(false, new Answer("Wear what?"));
        }

        var name = ThingName.Parse(target);
        var found = name?.In(_things.Meant(player, name).Carried) ?? [];

        // "wear all" and "wear all.ring" - wear those that can be worn
        if (name is { Everything: true } || (name is { Several: true } && found.Count > 0))
        {
            return WearSeveral(player, name, found);
        }

        if (found.Count == 0)
        {
            return new WearResult(false, new Answer("You don't have that."));
        }

        var obj = found[0];

        // Determine which slot(s) to try wearing it in
        var slots = DetermineSlots(obj.Definition);
        if (slots.Count == 0)
        {
            return new WearResult(false, new Answer("$p cannot be worn.", obj.Definition));
        }

        // Try each potential slot until we find one that works
        var equipment = player.Equipment;
        foreach (var slot in slots)
        {
            // Check if slot is available
            if (!equipment.ContainsKey(slot))
            {
                // Try to equip the object
                if (_worldState.EquipObject(player, obj.InstanceId, slot))
                {
                    // Return object so CommandHandler can use ActMessage
                    return new WearResult(true, null, obj.Definition);
                }
            }
        }

        // All slots occupied
        return new WearResult(
            false, new Answer($"You are already wearing something on your {GetSlotName(slots[0])}."));
    }

    private WearResult WearSeveral(PlayerState player, ThingName name, IReadOnlyList<ObjectInstance> found)
    {
        var wornObjects = new List<ObjectDefinition>();
        var equipment = player.Equipment;

        foreach (var obj in found)
        {
            // Determine which slot(s) to try wearing it in
            var slots = DetermineSlots(obj.Definition);
            if (slots.Count == 0)
            {
                // Not wearable, skip silently (matches legacy behavior)
                continue;
            }

            // Try each potential slot until we find one that works
            bool equipped = false;
            foreach (var slot in slots)
            {
                // Check if slot is available
                if (!equipment.ContainsKey(slot))
                {
                    // Try to equip the object
                    if (_worldState.EquipObject(player, obj.InstanceId, slot))
                    {
                        wornObjects.Add(obj.Definition);
                        equipment = player.Equipment; // Refresh equipment state
                        equipped = true;
                        break;
                    }
                }
            }
            
            if (!equipped)
            {
                // All slots occupied, skip silently (matches legacy behavior)
                continue;
            }
        }

        if (wornObjects.Count == 0)
        {
            return new WearResult(false, name.Everything
                ? new Answer("You don't have anything you can wear.")
                : new Answer("You can't wear any $t.", Typed: name.Keyword));
        }

        // Return list of worn objects so CommandHandler can use ActMessage for each
        return new WearResult(true, null, Objects: wornObjects);
    }

    /// <summary>
    /// Determine all potential equipment slots for an object.
    /// Returns slots in priority order (e.g., Neck1 before Neck2).
    /// Legacy: handler.c wear command tries primary slot, then alternative slots.
    /// </summary>
    private static List<EquipmentSlot> DetermineSlots(ObjectDefinition obj)
    {
        var slots = new List<EquipmentSlot>();
        
        // Map wear slot names to EquipmentSlot enum
        // Prioritize common single slots first
        if (obj.WearSlots.Contains("Body")) { slots.Add(EquipmentSlot.Body); return slots; }
        if (obj.WearSlots.Contains("Head")) { slots.Add(EquipmentSlot.Head); return slots; }
        if (obj.WearSlots.Contains("Legs")) { slots.Add(EquipmentSlot.Legs); return slots; }
        if (obj.WearSlots.Contains("Feet")) { slots.Add(EquipmentSlot.Feet); return slots; }
        if (obj.WearSlots.Contains("Hands")) { slots.Add(EquipmentSlot.Hands); return slots; }
        if (obj.WearSlots.Contains("Arms")) { slots.Add(EquipmentSlot.Arms); return slots; }
        if (obj.WearSlots.Contains("About")) { slots.Add(EquipmentSlot.About); return slots; }
        if (obj.WearSlots.Contains("Waist")) { slots.Add(EquipmentSlot.Waist); return slots; }
        if (obj.WearSlots.Contains("Shield")) { slots.Add(EquipmentSlot.Shield); return slots; }
        if (obj.WearSlots.Contains("Light")) { slots.Add(EquipmentSlot.Light); return slots; }
        
        // Handle dual slots (neck, wrist, finger) - try both slots
        if (obj.WearSlots.Contains("Neck") || obj.WearSlots.Contains("Neck1") || obj.WearSlots.Contains("Neck2"))
        {
            slots.Add(EquipmentSlot.Neck1);
            slots.Add(EquipmentSlot.Neck2);
            return slots;
        }
        
        if (obj.WearSlots.Contains("Wrist") || obj.WearSlots.Contains("WristRight") || obj.WearSlots.Contains("WristLeft"))
        {
            slots.Add(EquipmentSlot.WristRight);
            slots.Add(EquipmentSlot.WristLeft);
            return slots;
        }
        
        if (obj.WearSlots.Contains("Finger") || obj.WearSlots.Contains("FingerRight") || obj.WearSlots.Contains("FingerLeft"))
        {
            slots.Add(EquipmentSlot.FingerRight);
            slots.Add(EquipmentSlot.FingerLeft);
            return slots;
        }
        
        // Don't auto-wear weapons/held items - use wield/hold instead
        return slots;
    }

    private static string GetSlotName(EquipmentSlot slot)
    {
        return slot switch
        {
            EquipmentSlot.Body => "body",
            EquipmentSlot.Head => "head",
            EquipmentSlot.Legs => "legs",
            EquipmentSlot.Feet => "feet",
            EquipmentSlot.Hands => "hands",
            EquipmentSlot.Arms => "arms",
            EquipmentSlot.About => "shoulders",
            EquipmentSlot.Waist => "waist",
            EquipmentSlot.Neck1 => "neck",
            EquipmentSlot.Neck2 => "neck",
            EquipmentSlot.WristRight => "right wrist",
            EquipmentSlot.WristLeft => "left wrist",
            EquipmentSlot.FingerRight => "right finger",
            EquipmentSlot.FingerLeft => "left finger",
            EquipmentSlot.Shield => "shield arm",
            EquipmentSlot.Light => "light source",
            _ => "body"
        };
    }
}

using EliteMud.Application.Commands.Shared;
using EliteMud.Game;

namespace EliteMud.Application.Commands;

/// <summary>
/// Shows what the character is wearing and wielding, in slot order. A slot with something they can't see has a row too, which
/// only says that something is there. Legacy: do_equipment, act.informative.c:2023
/// </summary>
[Command("equipment", Aliases = ["eq"], DuringWait = true)]
public sealed class EquipmentCommand(Things things) : ICommand
{
    public void Run(CommandContext context)
    {
        var equipment = context.Actor.Equipment;

        context.Reply("You are using:");

        if (equipment.Count == 0)
        {
            context.Reply(" Nothing.");
            return;
        }

        var seen = things.SeenBy(context.Actor).Worn;

        // Display equipment in slot order
        var slots = new[]
        {
            (EquipmentSlot.Light, "Light"),
            (EquipmentSlot.FingerRight, "Finger"),
            (EquipmentSlot.FingerLeft, "Finger"),
            (EquipmentSlot.Neck1, "Neck"),
            (EquipmentSlot.Neck2, "Neck"),
            (EquipmentSlot.Body, "Body"),
            (EquipmentSlot.Head, "Head"),
            (EquipmentSlot.Legs, "Legs"),
            (EquipmentSlot.Feet, "Feet"),
            (EquipmentSlot.Hands, "Hands"),
            (EquipmentSlot.Arms, "Arms"),
            (EquipmentSlot.Shield, "Shield"),
            (EquipmentSlot.About, "About Body"),
            (EquipmentSlot.Waist, "Waist"),
            (EquipmentSlot.WristRight, "Wrist"),
            (EquipmentSlot.WristLeft, "Wrist"),
            (EquipmentSlot.Wield, "Wielded"),
            (EquipmentSlot.Hold, "Held"),
            (EquipmentSlot.Wield2, "Wielded (2)"),
            (EquipmentSlot.BothHands, "Both Hands")
        };

        foreach (var (slot, slotName) in slots)
        {
            if (equipment.TryGetValue(slot, out var obj))
            {
                var name = things.NameFor(context.Actor, obj);
                var shown = seen.Contains(obj) ? name : $"{TextCleaner.Capitalize(name)}.";
                if (!string.IsNullOrWhiteSpace(shown))
                {
                    context.Reply($"  <{slotName,-15}> {shown}");
                }
            }
        }
    }
}

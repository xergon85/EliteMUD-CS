using EliteMud.Application.Commands.Shared;
using EliteMud.Game;

namespace EliteMud.Application.Commands;

/// <summary>Shows what the character is wearing and wielding, in slot order.</summary>
[Command("equipment", Aliases = ["eq"], DuringWait = true)]
public sealed class EquipmentCommand : ICommand
{
    public void Run(CommandContext context)
    {
        var equipment = context.Actor.Equipment;
        
        if (equipment.Count == 0)
        {
            context.Reply("You are not wearing or wielding anything.");
            return;
        }

        context.Reply("You are using:");
        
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
                var description = obj.Definition.ShortDescription?.Trim() ?? "";
                if (!string.IsNullOrWhiteSpace(description))
                {
                    context.Reply($"  <{slotName,-15}> {description}");
                }
            }
        }
    }
}

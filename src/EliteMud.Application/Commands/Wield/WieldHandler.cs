using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Commands.Wield;

/// <param name="Refusal">Why it is refused; null when it is wielded</param>
public sealed record WieldResult(bool Success, Answer? Refusal, ObjectDefinition? Object = null);

public sealed class WieldHandler
{
    private readonly IWorldState _worldState;
    private readonly Things _things;

    public WieldHandler(IWorldState worldState, Things things)
    {
        _worldState = worldState;
        _things = things;
    }

    public WieldResult Handle(PlayerState player, string target)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            return new WieldResult(false, new Answer("Wield what?"));
        }

        // Seen or not. Legacy: do_wield, act.obj2.c:879
        var obj = ThingName.Parse(target)?.OneIn(_things.Around(player).Carried);

        if (obj == null)
        {
            return new WieldResult(false, new Answer("You don't have that."));
        }

        // Check if object can be wielded
        if (!obj.Definition.WearSlots.Contains("Wield") && 
            !obj.Definition.WearSlots.Contains("WieldTwoHanded") &&
            !obj.Definition.WearSlots.Contains("BothHands"))
        {
            return new WieldResult(false, new Answer("$p cannot be wielded.", obj.Definition));
        }

        // Determine wield slot (prefer Wield over two-handed)
        var slot = obj.Definition.WearSlots.Contains("Wield") 
            ? EquipmentSlot.Wield 
            : EquipmentSlot.BothHands;

        // Check if slot is already occupied
        // Legacy: act.obj2.c:680-683 shows "You're already wielding $p."
        var equipment = player.Equipment;
        if (equipment.TryGetValue(slot, out var alreadyEquipped))
        {
            return new WieldResult(false, new Answer("You're already wielding $p.", alreadyEquipped.Definition));
        }

        // Try to equip the object
        if (_worldState.EquipObject(player, obj.InstanceId, slot))
        {
            return new WieldResult(true, null, obj.Definition);
        }
        else
        {
            return new WieldResult(false, new Answer("You can't wield that right now."));
        }
    }
}

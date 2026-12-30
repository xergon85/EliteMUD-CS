using EliteMud.Application.Commands.Shared;

namespace EliteMud.Application.Commands;

/// <summary>
/// Shows what the character can see of what they are carrying, the same things on one row. A full bag that they can't see
/// reads as an empty one. Legacy: do_inventory, act.informative.c:2006
/// </summary>
[Command("inventory", Aliases = ["inv", "i"], DuringWait = true)]
public sealed class InventoryCommand(Things things) : ICommand
{
    public void Run(CommandContext context)
    {
        context.Reply("You are carrying:");

        var inventory = things.SeenBy(context.Actor).Carried;
        if (inventory.Count == 0)
        {
            context.Reply("      Nothing.");
            return;
        }

        foreach (var line in ObjectFormatter.FormatObjectList(inventory))
        {
            context.Reply(line);
        }
    }
}

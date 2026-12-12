using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Commands;

/// <summary>Shows what the character is carrying, newest first and identical items stacked.</summary>
[Command("inventory", Aliases = ["inv", "i"], DuringWait = true)]
public sealed class InventoryCommand : ICommand
{
    public void Run(CommandContext context)
    {
        var inventory = context.Actor.Inventory;
        
        if (inventory.Count == 0)
        {
            context.Reply("You are not carrying anything.");
            return;
        }

        context.Reply("You are carrying:");
        
        // Use ObjectFormatter for stacking and proper ordering (newest first)
        foreach (var line in ObjectFormatter.FormatObjectList(inventory))
        {
            context.Reply(line);
        }
    }
}

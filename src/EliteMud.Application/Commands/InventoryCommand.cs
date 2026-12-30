using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Commands;

/// <summary>Shows what the character is carrying, the same things on one row.</summary>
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
        
        foreach (var line in ObjectFormatter.FormatObjectList(inventory))
        {
            context.Reply(line);
        }
    }
}

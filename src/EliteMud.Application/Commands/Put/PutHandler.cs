using EliteMud.Application.Commands.Shared;
using EliteMud.Game;

namespace EliteMud.Application.Commands.Put;

public sealed record PutResult(bool Success, string Message, List<ObjectDefinition>? Objects = null, string? ContainerName = null);

public sealed class PutHandler
{
    private readonly Things _things;

    public PutHandler(Things things)
    {
        _things = things;
    }

    /// <summary>
    /// Handle put command - put an item into a container.
    /// Syntax: put <item> <container>
    /// Supports: put all <container>, put all.item <container>
    /// Legacy: do_put() in act.obj1.c:844-925
    /// </summary>
    public PutResult Handle(PlayerState player, string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return new PutResult(false, "Put what in what?");
        }

        // Parse arguments: "put <item> <container>"
        var parts = input.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
        
        if (parts.Length < 2)
        {
            return new PutResult(false, "Put what in what?");
        }

        var itemName = parts[0];
        var containerName = parts[1];

        // Find the container first (needed for all patterns)
        var around = _things.Around(player);
        var container = ThingName.Parse(containerName)?.OneIn(around.Carried, around.OnTheFloor);
        if (container is null)
        {
            return new PutResult(false, $"You don't see {GetArticle(containerName)} {containerName} here.");
        }

        // Check if it's actually a container
        if (container.Definition.Details?.Container is null)
        {
            return new PutResult(false, $"The {container.Definition.ShortDescription} is not a container.");
        }

        var containerDetails = container.Definition.Details.Container;

        // Check if container is closeable and closed
        if (containerDetails.Flags.Contains("Closeable", StringComparer.OrdinalIgnoreCase) && container.IsClosed)
        {
            return new PutResult(false, $"The {container.Definition.ShortDescription} is closed.");
        }

        if (ThingName.Parse(itemName) is not { } name)
        {
            return new PutResult(false, $"Invalid target: {itemName}");
        }

        // "put all <container>" and "put all.item <container>"
        if (name.Several)
        {
            return PutSeveralIntoContainer(player, container, name, name.In(around.Carried));
        }

        if (name.OneIn(around.Carried) is not { } item)
        {
            return new PutResult(false, $"You don't have {GetArticle(name.Keyword)} {name.Keyword}.");
        }

        // Check if putting item into itself
        if (item.InstanceId == container.InstanceId)
        {
            return new PutResult(false, "You can't put something inside of itself.");
        }

        // Check container capacity (weight limit)
        int containerCurrentWeight = CalculateWeight(container);
        int itemWeight = item.Definition.Weight;
        int capacity = containerDetails.Capacity;

        if (capacity > 0 && (containerCurrentWeight + itemWeight) > capacity)
        {
            return new PutResult(false, $"The {container.Definition.ShortDescription} is full.");
        }

        // Remove from player inventory and add to container
        if (!player.RemoveFromInventory(item))
        {
            return new PutResult(false, "You can't put that away.");
        }

        container.AddItem(item);
        
        return new PutResult(
            true, 
            $"You put {item.Definition.ShortDescription} in {container.Definition.ShortDescription}.");
    }

    /// <summary>
    /// Put all items (or all matching items) into a container.
    /// </summary>
    /// <param name="player">The player</param>
    /// <param name="container">The target container</param>
    /// <param name="name">What was typed for the items, for the answers</param>
    /// <param name="itemsToPut">The items it means</param>
    private static PutResult PutSeveralIntoContainer(
        PlayerState player, ObjectInstance container, ThingName name, IReadOnlyList<ObjectInstance> itemsToPut)
    {
        if (itemsToPut.Count == 0)
        {
            var message = name.Everything
                ? "You aren't carrying anything."
                : $"You don't have any {name.Keyword}.";
            return new PutResult(false, message);
        }

        var containerDetails = container.Definition.Details!.Container!;
        var putObjects = new List<ObjectDefinition>();

        foreach (var item in itemsToPut)
        {
            // Skip putting container into itself
            if (item.InstanceId == container.InstanceId)
                continue;

            // Check capacity for each item
            int containerCurrentWeight = CalculateWeight(container);
            int itemWeight = item.Definition.Weight;
            int capacity = containerDetails.Capacity;

            if (capacity > 0 && (containerCurrentWeight + itemWeight) > capacity)
            {
                // Container is full, stop adding more
                break;
            }

            // Try to put the item
            if (player.RemoveFromInventory(item))
            {
                container.AddItem(item);
                putObjects.Add(item.Definition);
            }
        }

        if (putObjects.Count == 0)
        {
            var message = name.Everything
                ? "You can't put anything in there."
                : $"You can't put any {name.Keyword} in there.";
            return new PutResult(false, message);
        }

        return new PutResult(true, string.Empty, Objects: putObjects, ContainerName: container.Definition.ShortDescription);
    }

    /// <summary>
    /// Calculate total weight of a container including its contents.
    /// Legacy: GET_OBJ_WEIGHT(obj) in utils.h - recursively adds contents
    /// </summary>
    private static int CalculateWeight(ObjectInstance obj)
    {
        int totalWeight = obj.Definition.Weight;
        
        foreach (var item in obj.Contents)
        {
            totalWeight += CalculateWeight(item);
        }
        
        return totalWeight;
    }

    private static string GetArticle(string word)
    {
        if (string.IsNullOrEmpty(word)) return "a";
        char first = char.ToLower(word[0]);
        return (first == 'a' || first == 'e' || first == 'i' || first == 'o' || first == 'u') ? "an" : "a";
    }
}

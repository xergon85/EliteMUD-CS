using EliteMud.Application.Commands.Shared;
using EliteMud.Game;

namespace EliteMud.Application.Commands.Put;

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
    public MovedThings Handle(PlayerState player, string input)
    {
        // Parse arguments: "put <item> <container>"
        var parts = (input ?? string.Empty).Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return Refused("Put what in what?");
        }

        var itemName = parts[0];
        var containerName = parts[1];

        // Find the container first (needed for all patterns)
        var around = _things.Around(player);
        var container = ThingName.Parse(containerName)?.OneIn(around.Carried, around.OnTheFloor);
        if (container is null)
        {
            return Refused($"You don't see {Article.Before(containerName)} $t here.", typed: containerName);
        }

        // Check if it's actually a container
        if (container.Definition.Details?.Container is not { } details)
        {
            return Refused("$p is not a container.", container);
        }

        // Check if container is closeable and closed
        if (details.Flags.Contains("Closeable", StringComparer.OrdinalIgnoreCase) && container.IsClosed)
        {
            return Refused("You'd better open it first!");
        }

        if (ThingName.Parse(itemName) is not { } name)
        {
            return Refused("Invalid target: $t", typed: itemName);
        }

        // "put all <container>" and "put all.item <container>": one at a time, and never the container itself
        if (name.Several)
        {
            var several = name.In(around.Carried).Where(item => item != container).ToList();
            if (several.Count == 0)
            {
                return name.Everything
                    ? Refused("You don't seem to have anything to put in it.")
                    : Refused("You don't seem to have any $t.", typed: $"{name.Keyword}s");
            }

            return MovedThings.All(several.Select(item => PutOne(player, item, container, details.Capacity)).ToList());
        }

        if (name.OneIn(around.Carried) is not { } one)
        {
            return Refused($"You aren't carrying {Article.Before(itemName)} $t.", typed: itemName);
        }

        return one == container
            ? Refused("You attempt to fold it into itself, but fail.")
            : PutOne(player, one, container, details.Capacity);
    }

    /// <summary>Legacy: perform_put() in act.obj1.c:159</summary>
    private static MovedThings PutOne(PlayerState player, ObjectInstance item, ObjectInstance container, int capacity)
    {
        // Check container capacity (weight limit)
        if (capacity > 0 && CalculateWeight(container) + item.Definition.Weight > capacity)
        {
            return MovedThings.Refused(new Answer("$p won't fit in $P.", item.Definition, container.Definition));
        }

        if (!player.RemoveFromInventory(item))
        {
            return Refused("You can't put that away.");
        }

        container.AddItem(item);
        return new MovedThings(
            true,
            [new Answer("You put $p in $P.", item.Definition, container.Definition, RoomSees: "$n puts $p in $P.")]);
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

    /// <param name="thing">$p in the text</param>
    /// <param name="typed">$t in the text</param>
    private static MovedThings Refused(string text, ObjectInstance? thing = null, string? typed = null) =>
        MovedThings.Refused(new Answer(text, thing?.Definition, Typed: typed));
}

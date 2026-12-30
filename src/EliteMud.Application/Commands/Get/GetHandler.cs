using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Game;
using Microsoft.Extensions.Logging;

namespace EliteMud.Application.Commands.Get;

/// <param name="ContainerName">What it was taken from, or null for the floor</param>
public sealed record TakenThing(ObjectDefinition Object, string? ContainerName = null);

/// <param name="Message">Why it is refused; empty when something was taken</param>
/// <param name="Taken">What was taken, in order</param>
public sealed record GetResult(bool Success, string Message, IReadOnlyList<TakenThing> Taken);

public sealed class GetHandler
{
    private readonly IWorldState _worldState;
    private readonly Things _things;
    private readonly ILogger<GetHandler> _log;

    public GetHandler(IWorldState worldState, Things things, ILogger<GetHandler> log)
    {
        _worldState = worldState;
        _things = things;
        _log = log;
    }

    /// <summary>
    /// Handle get command - supports both "get <item>" and "get <item> <container>"
    /// Legacy: do_get() and get_from_container() in act.obj1.c:761-842, 649-724
    /// </summary>
    public GetResult Handle(PlayerState player, string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return Refused("Get what?");
        }

        // Parse arguments: "get <item>" or "get <item> <container>"
        var parts = input.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
        var itemName = parts[0];
        var containerName = parts.Length > 1 ? parts[1] : null;

        // If container specified, get from container
        if (!string.IsNullOrWhiteSpace(containerName))
        {
            return GetFromContainer(player, itemName, containerName);
        }

        // Otherwise, get from room
        return GetFromRoom(player, itemName);
    }

    /// <summary>
    /// Get from the floor of the room.
    /// Legacy: get_from_room() in act.obj1.c:727-757
    /// </summary>
    private GetResult GetFromRoom(PlayerState player, string target)
    {
        var name = ThingName.Parse(target);
        var found = name?.In(_things.Around(player).OnTheFloor) ?? [];
        if (found.Count == 0 && name is not { Everything: true })
        {
            return Refused($"You don't see {GetArticle(target)} {target} here.");
        }

        var taken = new List<TakenThing>();
        foreach (var thing in found)
        {
            if (_worldState.TakeObject(player, thing.InstanceId))
            {
                taken.Add(new TakenThing(thing.Definition));
            }
        }

        if (taken.Count == 0)
        {
            return Refused(name is { Several: true }
                ? "There doesn't seem to be anything you can get here."
                : "You can't take that.");
        }

        return Got(taken);
    }

    /// <summary>
    /// Get from a container (corpse, bag, etc.), or from every one of that name.
    /// Legacy: get_from_container() in act.obj1.c:649-724
    /// </summary>
    private GetResult GetFromContainer(PlayerState player, string itemName, string containerName)
    {
        if (ThingName.Parse(containerName) is not { } bagName)
        {
            return Refused($"Invalid container target: {containerName}");
        }

        if (bagName is { Several: true, Everything: false })
        {
            return GetFromAllContainers(player, itemName, bagName);
        }

        var around = _things.Around(player);
        if (bagName.OneIn(around.Carried, around.OnTheFloor) is not { } container)
        {
            return Refused($"You don't have {GetArticle(containerName)} {containerName}.");
        }

        var containerText = container.Definition.ShortDescription;
        if (!IsContainer(container))
        {
            return Refused($"The {containerText} is not a container.");
        }

        if (IsShut(container))
        {
            return Refused($"The {containerText} is closed.");
        }

        if (ThingName.Parse(itemName) is not { } name)
        {
            return Refused($"Invalid target: {itemName}");
        }

        var found = name.In(container.Contents);
        if (found.Count == 0)
        {
            return Refused(name switch
            {
                { Everything: true } => $"The {containerText} is empty.",
                { Several: true } => $"There doesn't seem to be any {name.Keyword} in the {containerText}.",
                _ => $"There doesn't seem to be {GetArticle(name.Keyword)} {name.Number}.{name.Keyword} in the {containerText}."
            });
        }

        var taken = Take(player, found, container);
        if (name.Everything)
        {
            LogLooting(player, container);
        }

        return Got(taken);
    }

    /// <summary>
    /// Get from every container of that name, those carried first, e.g. "get all.potion all.bag". Closed ones are passed
    /// over. Legacy: the FIND_ALLDOT case of do_get(), act.obj1.c:803-824
    /// </summary>
    private GetResult GetFromAllContainers(PlayerState player, string itemName, ThingName bagName)
    {
        var around = _things.Around(player);
        var containers = bagName.In(around.Carried).Concat(bagName.In(around.OnTheFloor)).Where(IsContainer).ToList();
        if (containers.Count == 0)
        {
            return Refused($"You can't seem to find any {bagName.Keyword}s here.");
        }

        var name = ThingName.Parse(itemName);
        var taken = new List<TakenThing>();
        foreach (var container in containers.Where(container => !IsShut(container)))
        {
            var found = name?.In(container.Contents) ?? [];
            if (found.Count > 0)
            {
                taken.AddRange(Take(player, found, container));
                LogLooting(player, container);
            }
        }

        return taken.Count > 0 ? Got(taken) : Refused($"You can't find any {itemName} in the {bagName.Keyword}s.");
    }

    private static List<TakenThing> Take(
        PlayerState player, IReadOnlyList<ObjectInstance> found, ObjectInstance container)
    {
        var taken = new List<TakenThing>();
        foreach (var thing in found)
        {
            if (container.RemoveItem(thing))
            {
                player.AddToInventory(thing);
                taken.Add(new TakenThing(thing.Definition, container.Definition.ShortDescription));
            }
        }

        return taken;
    }

    /// <summary>Another player's corpse (value[3]=2) goes in the log. Legacy: fight.c:672-673</summary>
    private void LogLooting(PlayerState player, ObjectInstance container)
    {
        bool isPlayerCorpse = container.Definition.Values.Count > 3 && container.Definition.Values[3] == 2;
        if (isPlayerCorpse && !container.Definition.ShortDescription.Contains(player.Name, StringComparison.OrdinalIgnoreCase))
        {
            _log.LogInformation(
                "[LOOT] {Player} looting {Container}.", player.Name, container.Definition.ShortDescription);
        }
    }

    private static bool IsContainer(ObjectInstance thing) =>
        thing.Definition.Type.Equals("container", StringComparison.OrdinalIgnoreCase);

    /// <summary>Closed, for what can be closed. A corpse (CorpseType > 0) never is.</summary>
    private static bool IsShut(ObjectInstance container)
    {
        var details = container.Definition.Details?.Container;
        return container.IsClosed
            && details is { CorpseType: <= 0 }
            && details.Flags.Contains("Closeable", StringComparer.OrdinalIgnoreCase);
    }

    private static GetResult Refused(string message) => new(false, message, []);

    private static GetResult Got(IReadOnlyList<TakenThing> taken) => new(true, string.Empty, taken);

    private static string GetArticle(string word)
    {
        if (string.IsNullOrEmpty(word)) return "a";
        char first = char.ToLower(word[0]);
        return (first == 'a' || first == 'e' || first == 'i' || first == 'o' || first == 'u') ? "an" : "a";
    }
}

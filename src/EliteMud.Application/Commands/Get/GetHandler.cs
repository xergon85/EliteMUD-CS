using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Game;
using Microsoft.Extensions.Logging;

namespace EliteMud.Application.Commands.Get;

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
    public MovedThings Handle(PlayerState player, string input)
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
    private MovedThings GetFromRoom(PlayerState player, string target)
    {
        var name = ThingName.Parse(target);
        var found = name?.In(_things.Around(player).OnTheFloor) ?? [];
        if (found.Count == 0 && name is not { Everything: true })
        {
            return name is { Several: true }
                ? Refused("You don't see any $t here.", typed: $"{name.Keyword}s")
                : Refused($"You don't see {Article.Before(target)} $t here.", typed: target);
        }

        var taken = new List<Answer>();
        foreach (var thing in found)
        {
            if (_worldState.TakeObject(player, thing.InstanceId))
            {
                taken.Add(Taken(player, thing));
            }
        }

        if (taken.Count == 0)
        {
            return Refused(name is { Several: true }
                ? "There doesn't seem to be anything you can get here."
                : "You can't take that.");
        }

        return new MovedThings(true, taken);
    }

    /// <summary>
    /// Get from a container (corpse, bag, etc.), or from every one of that name.
    /// Legacy: do_get() in act.obj1.c:761-842
    /// </summary>
    private MovedThings GetFromContainer(PlayerState player, string itemName, string containerName)
    {
        if (ThingName.Parse(containerName) is not { } bagName)
        {
            return Refused("Invalid container target: $t", typed: containerName);
        }

        if (bagName is { Several: true, Everything: false })
        {
            return GetFromAllContainers(player, itemName, bagName);
        }

        var around = _things.Around(player);
        if (bagName.OneIn(around.Carried, around.OnTheFloor) is not { } container)
        {
            return Refused($"You don't have {Article.Before(containerName)} $t.", typed: containerName);
        }

        if (!IsContainer(container))
        {
            return Refused("$p is not a container.", container);
        }

        var result = TakeFrom(player, itemName, container);
        if (result.Success && ThingName.Parse(itemName) is { Everything: true })
        {
            LogLooting(player, container);
        }

        return result;
    }

    /// <summary>
    /// Get from every container of that name, those carried first, e.g. "get all.potion all.bag". Each answers for itself.
    /// Legacy: the FIND_ALLDOT case of do_get(), act.obj1.c:803-824
    /// </summary>
    private MovedThings GetFromAllContainers(PlayerState player, string itemName, ThingName bagName)
    {
        var around = _things.Around(player);
        var containers = bagName.In(around.Carried).Concat(bagName.In(around.OnTheFloor)).Where(IsContainer).ToList();
        if (containers.Count == 0)
        {
            return Refused("You can't seem to find any $t here.", typed: $"{bagName.Keyword}s");
        }

        if (ThingName.Parse(itemName) is null)
        {
            return Refused("You can't find any $t.", typed: $"{itemName} in the {bagName.Keyword}s");
        }

        var results = new List<MovedThings>();
        foreach (var container in containers)
        {
            var result = TakeFrom(player, itemName, container);
            results.Add(result);
            if (result.Success)
            {
                LogLooting(player, container);
            }
        }

        return MovedThings.All(results);
    }

    /// <summary>Legacy: get_from_container() in act.obj1.c:649-724</summary>
    private static MovedThings TakeFrom(PlayerState player, string itemName, ObjectInstance container)
    {
        if (IsShut(container))
        {
            return Refused("$p is closed.", container);
        }

        if (ThingName.Parse(itemName) is not { } name)
        {
            return Refused("Invalid target: $t", typed: itemName);
        }

        var found = name.In(container.Contents);
        if (found.Count == 0)
        {
            return name switch
            {
                { Everything: true } => Refused("$p doesn't contain anything you can get.", container),
                { Several: true } => Refused("You can't find any $t in $p.", container, $"{name.Keyword}s"),
                _ => Refused(
                    $"There doesn't seem to be {Article.Before(itemName)} $t in $p.", container, itemName)
            };
        }

        var taken = new List<Answer>();
        foreach (var thing in found)
        {
            if (container.RemoveItem(thing))
            {
                player.AddToInventory(thing);
                taken.Add(Taken(player, thing, container));
            }
        }

        return new MovedThings(taken.Count > 0, taken);
    }

    /// <summary>
    /// What is read of a thing that has just come into the inventory. Coins don't stay there: they become the player's gold,
    /// and only now is it read how many they are. Legacy: get_check_money() in act.obj1.c:632
    /// </summary>
    /// <param name="from">What it was in, or null for the floor</param>
    private static Answer Taken(PlayerState player, ObjectInstance thing, ObjectInstance? from = null)
    {
        var origin = from is null ? "" : " from $P";
        if (Coins.In(thing) is not { } amount)
        {
            return new Answer($"You get $p{origin}.", thing.Definition, from?.Definition, RoomSees: $"$n gets $p{origin}.");
        }

        player.RemoveFromInventory(thing);
        player.GainGold(amount);
        return new Answer(
            $"You get $t{origin}.", Other: from?.Definition, Typed: Coins.Counted(amount), RoomSees: $"$n gets $t{origin}.");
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

    /// <param name="thing">$p in the text</param>
    /// <param name="typed">$t in the text</param>
    private static MovedThings Refused(string text, ObjectInstance? thing = null, string? typed = null) =>
        MovedThings.Refused(new Answer(text, thing?.Definition, Typed: typed));
}

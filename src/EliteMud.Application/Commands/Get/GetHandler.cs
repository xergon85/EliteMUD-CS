using EliteMud.Application.Characters;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Game;
using Microsoft.Extensions.Logging;

namespace EliteMud.Application.Commands.Get;

public sealed class GetHandler
{
    private const string NoMoreGold = "You can't carry any more gold.";
    private const string NothingOnTheFloor = "There doesn't seem to be anything you can get here.";
    private const string NothingInIt = "$p doesn't contain anything you can get.";

    private readonly IWorldState _worldState;
    private readonly Things _things;
    private readonly CarryLimits _limits;
    private readonly ILogger<GetHandler> _log;

    public GetHandler(IWorldState worldState, Things things, CarryLimits limits, ILogger<GetHandler> log)
    {
        _worldState = worldState;
        _things = things;
        _limits = limits;
        _log = log;
    }

    /// <summary>
    /// Handle get command - supports both "get <item>" and "get <item> <container>"
    /// Legacy: do_get() and get_from_container() in act.obj1.c:761-842, 649-724
    /// </summary>
    public MovedThings Handle(PlayerState player, string input)
    {
        if (_limits.HandsAreFull(player))
        {
            return Refused("Your arms are already full!");
        }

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
        var found = name?.In(_things.SeenBy(player).OnTheFloor) ?? [];
        if (found.Count == 0 && name is not { Everything: true })
        {
            return name is { Several: true }
                ? Refused("You don't see any $t here.", typed: $"{name.Keyword}s")
                : Refused($"You don't see {Article.Before(target)} $t here.", typed: target);
        }

        var taken = MovedThings.All(found.Select(thing => Take(player, thing)).ToList());
        if (name is { Everything: true } && !taken.Success)
        {
            return taken.Then(new Answer(NothingOnTheFloor));
        }

        if (taken.Answers.Count == 0)
        {
            return Refused(name is { Several: true } ? NothingOnTheFloor : "You can't take that.");
        }

        return taken;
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

        var around = _things.SeenBy(player);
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
        var around = _things.SeenBy(player);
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
    private MovedThings TakeFrom(PlayerState player, string itemName, ObjectInstance container)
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
                { Everything: true } => Refused(NothingInIt, container),
                { Several: true } => Refused("You can't find any $t in $p.", container, $"{name.Keyword}s"),
                _ => Refused(
                    $"There doesn't seem to be {Article.Before(itemName)} $t in $p.", container, itemName)
            };
        }

        var isCarried = _things.SeenBy(player).Carried.Contains(container);
        var taken = MovedThings.All(found.Select(thing => Take(player, thing, container, isCarried)).ToList());
        return name.Everything && !taken.Success
            ? taken.Then(new Answer(NothingInIt, container.Definition))
            : taken;
    }

    /// <summary>
    /// Why they can't take it, about $p; null if they can. What is in a bag they carry is no heavier in their hands, and
    /// only has to find room there. Legacy: can_take_obj() in act.obj1.c:598, and :173 for the bag
    /// </summary>
    private string? WhyNotTake(PlayerState player, ObjectInstance thing, bool inCarriedBag)
    {
        if (_limits.HandsAreFull(player))
        {
            return inCarriedBag
                ? "$p: You can't carry anymore items in your hands."
                : "$p: You can't carry that many items.";
        }

        if (inCarriedBag)
        {
            return null;
        }

        if (_limits.IsTooHeavy(player, thing))
        {
            return "$p: You can't carry that much weight.";
        }

        return thing.Definition.CanBeTaken ? null : "$p: You can't take that!";
    }

    /// <summary>One thing, or as many of a pile's coins as there is room for.</summary>
    /// <param name="from">What it is in, or null for the floor</param>
    /// <param name="inCarriedBag">Whether what it is in is carried by the player</param>
    private MovedThings Take(
        PlayerState player, ObjectInstance thing, ObjectInstance? from = null, bool inCarriedBag = false)
    {
        if (WhyNotTake(player, thing, inCarriedBag) is { } why)
        {
            return Refused(why, thing);
        }

        var amount = Coins.In(thing);
        if (amount is not null && player.Purse.IsFull)
        {
            return Refused(NoMoreGold);
        }

        if (!MoveToInventory(player, thing, from))
        {
            return new MovedThings(false, []);
        }

        var origin = from is null ? "" : " from $P";
        return amount is { } coins
            ? new MovedThings(true, CoinsToGold(player, thing, coins, from, origin))
            : new MovedThings(true, [new Answer(
                $"You get $p{origin}.", thing.Definition, from?.Definition, RoomSees: $"$n gets $p{origin}.")]);
    }

    private bool MoveToInventory(PlayerState player, ObjectInstance thing, ObjectInstance? from)
    {
        if (from is null)
        {
            return _worldState.TakeObject(player, thing.InstanceId);
        }

        if (!from.RemoveItem(thing))
        {
            return false;
        }

        player.AddToInventory(thing);
        return true;
    }

    /// <summary>
    /// Coins don't stay in the inventory: they become gold, and only now is it read how many they are. Those there is no
    /// room for are left where they were, as a smaller pile. Legacy: get_check_money() in act.obj1.c:632
    /// </summary>
    private List<Answer> CoinsToGold(
        PlayerState player, ObjectInstance pile, int amount, ObjectInstance? from, string origin)
    {
        player.RemoveFromInventory(pile);
        var gained = player.Purse.Add(amount);
        var answers = new List<Answer>
        {
            new($"You get $t{origin}.", Other: from?.Definition, Typed: Coins.Counted(gained), RoomSees: $"$n gets $t{origin}.")
        };
        if (gained < amount)
        {
            _worldState.LeaveCoins(amount - gained, player.RoomId, from);
            answers.Add(new Answer(NoMoreGold));
        }

        return answers;
    }

    /// <summary>
    /// Another player's corpse (value[3]=2) goes in the log. It is their own if their name is a word in it. Legacy:
    /// get_from_container() in act.obj1.c:649
    /// </summary>
    private void LogLooting(PlayerState player, ObjectInstance container)
    {
        bool isPlayerCorpse = container.Definition.Values.Count > 3 && container.Definition.Values[3] == 2;
        if (isPlayerCorpse && !NameRule.IsName(player.Name, container.Definition.ShortDescription))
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

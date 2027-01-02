using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Commands.Drop;

/// <param name="Success">Whether anything was dropped</param>
/// <param name="Answers">What was dropped and what was refused, in order</param>
/// <param name="RoomIsTold">What the room is told of coins, an act() template, or null</param>
public sealed record DropResult(bool Success, IReadOnlyList<Answer> Answers, string? RoomIsTold = null);

public sealed class DropHandler
{
    private readonly IWorldState _worldState;
    private readonly Things _things;

    public DropHandler(IWorldState worldState, Things things)
    {
        _worldState = worldState;
        _things = things;
    }

    /// <summary>Legacy: do_drop(), act.obj1.c:876</summary>
    public DropResult Handle(PlayerState player, string target)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            return Refused("What do you want to drop?");
        }

        var (first, second) = ArgumentReader.TwoWords(target);
        if (ArgumentReader.Number(first) is { } amount && ArgumentReader.MeansCoins(second))
        {
            return DropCoins(player, amount);
        }

        if (ThingName.IsAllOfNothing(target))
        {
            return Refused("What do you want to drop all of?");
        }

        var name = ThingName.Parse(target);
        var found = name?.In(_things.Meant(player, name).Carried) ?? [];
        if (found.Count == 0)
        {
            var typed = target.Trim();
            return name switch
            {
                { Everything: true } => Refused("You don't seem to be carrying anything."),
                { Several: true } => Refused("You don't seem to have any $t.", $"{name.Keyword}s"),
                _ => Refused($"You don't seem to have {Article.Before(typed)} $t.", typed)
            };
        }

        var dropped = MovedThings.All(found.Select(thing => DropOne(player, thing)).ToList());
        return new DropResult(dropped.Success, dropped.Answers);
    }

    /// <summary>One thing, unless it is cursed. Legacy: act.obj1.c:206 for the curse</summary>
    private MovedThings DropOne(PlayerState player, ObjectInstance thing)
    {
        if (thing.Definition.IsCursed)
        {
            return MovedThings.Refused(new Answer("You cannot drop $p, it must be CURSED!", thing.Definition));
        }

        return _worldState.DropObject(player, thing.InstanceId)
            ? new MovedThings(true, [new Answer("You drop $p.", thing.Definition, RoomSees: "$n drops $p.")])
            : MovedThings.Refused(new Answer("You can't drop that."));
    }

    /// <summary>Coins from the purse become a pile on the floor. Legacy: perform_drop_gold(), act.obj1.c:845</summary>
    private DropResult DropCoins(PlayerState player, long amount)
    {
        if (amount == 0)
        {
            return Refused("Heh heh heh.. we are jolly funny today, eh?");
        }

        if (!player.Purse.TryTake(amount))
        {
            return Refused("You don't have that many coins!");
        }

        _worldState.LeaveCoins((int)amount, player.RoomId, container: null); // it fits, since the purse had them
        player.Wait(CombatConstants.WaitStates.DropCoins);
        return new DropResult(true, [new Answer("You drop some gold.")], RoomIsTold: "$n drops some gold.");
    }

    /// <param name="typed">$t in the text</param>
    private static DropResult Refused(string text, string? typed = null) => new(false, [new Answer(text, Typed: typed)]);
}

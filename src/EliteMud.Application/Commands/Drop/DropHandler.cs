using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Commands.Drop;

/// <param name="Message">Why it is refused, or what they read of coins they dropped; empty when it was things</param>
/// <param name="Objects">The things that were dropped, one or more; null when it is refused, and for coins</param>
/// <param name="RoomIsTold">What the room is told of the coins, an act() template, or null</param>
public sealed record DropResult(
    bool Success, string Message, IReadOnlyList<ObjectDefinition>? Objects = null, string? RoomIsTold = null);

public sealed class DropHandler
{
    private readonly IWorldState _worldState;
    private readonly Things _things;

    public DropHandler(IWorldState worldState, Things things)
    {
        _worldState = worldState;
        _things = things;
    }

    public DropResult Handle(PlayerState player, string target)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            return new DropResult(false, "Drop what?");
        }

        var (first, second) = ArgumentReader.TwoWords(target);
        if (ArgumentReader.Number(first) is { } amount && ArgumentReader.MeansCoins(second))
        {
            return DropCoins(player, amount);
        }

        if (ThingName.Parse(target) is not { } name)
        {
            return new DropResult(false, $"Invalid target: {target}");
        }

        var found = name.In(_things.Meant(player, name).Carried);
        if (found.Count == 0)
        {
            return new DropResult(false, name switch
            {
                { Everything: true } => "You aren't carrying anything.",
                { Several: true } => $"You don't have any {name.Keyword}.",
                _ => "You don't have that."
            });
        }

        var dropped = new List<ObjectDefinition>();
        foreach (var thing in found)
        {
            if (_worldState.DropObject(player, thing.InstanceId))
            {
                dropped.Add(thing.Definition);
            }
        }

        if (dropped.Count == 0)
        {
            return new DropResult(false, name switch
            {
                { Everything: true } => "You can't seem to drop anything.",
                { Several: true } => $"You can't drop any {name.Keyword}.",
                _ => "You can't drop that."
            });
        }

        return new DropResult(true, string.Empty, dropped);
    }

    /// <summary>Coins from the purse become a pile on the floor. Legacy: perform_drop_gold(), act.obj1.c:845</summary>
    private DropResult DropCoins(PlayerState player, long amount)
    {
        if (amount == 0)
        {
            return new DropResult(false, "Heh heh heh.. we are jolly funny today, eh?");
        }

        if (!player.Purse.TryTake(amount))
        {
            return new DropResult(false, "You don't have that many coins!");
        }

        _worldState.LeaveCoins((int)amount, player.RoomId, container: null); // it fits, since the purse had them
        player.Wait(CombatConstants.WaitStates.DropCoins);
        return new DropResult(true, "You drop some gold.", RoomIsTold: "$n drops some gold.");
    }
}

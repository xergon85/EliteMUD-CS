using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Progression;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Commands;

/// <summary>
///     Get out of a fight through a random exit; a player loses experience for it (legacy do_flee,
///     act.offensive.c:379-478). Wimpy makes the same escape with <see cref="AttemptFlee" /> and
///     <see cref="ApplyFleeResult" />, worded its own way.
/// </summary>
[Command("flee", Aliases = ["f"])]
public sealed class FleeCommand(IWorldState worldState, CombatExperience experience) : ICommand
{
    public void Run(CommandContext context)
    {
        var actor = context.Actor;

        if (WhyNot(actor) is { } reason)
        {
            context.Reply(reason);
            return;
        }

        // Legacy: act.offensive.c:443
        context.Act.ToNotChar(actor, "$n panics, and attempts to flee.");

        var result = AttemptFlee(actor, actor.RoomId);
        if (!result.Success)
        {
            // Legacy: act.offensive.c:421
            context.Reply("PANIC!  You couldn't escape!");
            return;
        }

        foreach (var line in ApplyFleeResult(actor, result)) context.Reply(line);

        // Legacy: act.offensive.c:454
        context.Reply("You flee head over heels.");
        context.LookAfterwards();
    }

    /// <summary>Why this character can't even try to flee, or null if they can (legacy act.offensive.c:388).</summary>
    public static string? WhyNot(ICombatant actor) =>
        actor.Position < Position.Fighting ? "You are in pretty bad shape, unable to flee!" : null;

    /// <summary>
    ///     Attempts to flee in a random direction. Doesn't ask whether the actor is able to (<see cref="WhyNot" />).
    ///     Returns FleeResult indicating success/failure and any state changes.
    /// </summary>
    public FleeResult AttemptFlee(ICombatant actor, int currentRoomId)
    {
        // Try to flee in 6 random directions (legacy: act.offensive.c:431)
        var random = new Random();
        var directions = new[]
        {
            Direction.North, Direction.East, Direction.South,
            Direction.West, Direction.Up, Direction.Down
        };

        for (var i = 0; i < 6; i++)
        {
            var attemptDirection = directions[random.Next(directions.Length)];

            // Check if you can move in that direction
            if (!worldState.World.TryMove(currentRoomId, attemptDirection, out var targetRoomId)) continue;

            // Closed exits block fleeing, doors or not
            if (worldState.IsExitClosed(currentRoomId, attemptDirection)) continue; // Try another direction

            // Calculate experience loss if fighting (legacy: act.offensive.c:425-427)
            var experienceLoss = CalculateExperienceLoss(actor, currentRoomId);

            // Move succeeded - return success result
            return new FleeResult(
                true,
                targetRoomId,
                experienceLoss,
                currentRoomId
            );
        }

        // No valid exits found (legacy: act.offensive.c:421)
        return new FleeResult(
            false,
            currentRoomId,
            0,
            currentRoomId
        );
    }

    /// <summary>
    ///     Applies the flee result to the actor and world state.
    ///     Handles movement, combat cleanup, and experience loss.
    ///     Returns the experience messages for the actor ("You lose N experience points."), to send before the
    ///     flee message as legacy does.
    /// </summary>
    public IReadOnlyList<string> ApplyFleeResult(ICombatant actor, FleeResult result)
    {
        if (!result.Success) return [];

        // Leaving the room stops the actor's fight
        worldState.Population.Move(actor, result.NewRoomId);

        var loss = experience.Fled(actor, result.ExperienceLoss).Messages;

        // Stop all mobs/players that were fighting us in the old room
        CombatCalculator.StopEveryoneFighting(actor, worldState.Population.CharactersIn(result.OldRoomId));

        return loss;
    }

    private int CalculateExperienceLoss(ICombatant actor, int currentRoomId)
    {
        // Experience loss is damage done to the opponent × its level (legacy do_flee); the opponent must still be here
        var opponent = actor.Fighting;
        if (opponent == null || !worldState.Population.CharactersIn(currentRoomId).Contains(opponent)) return 0;

        var damageDone = opponent.MaxHitPoints - opponent.HitPoints;
        return damageDone * opponent.Level;
    }
}

/// <summary>
///     Result of a flee attempt.
/// </summary>
public sealed record FleeResult(
    bool Success,
    int NewRoomId,
    int ExperienceLoss,
    int OldRoomId
);
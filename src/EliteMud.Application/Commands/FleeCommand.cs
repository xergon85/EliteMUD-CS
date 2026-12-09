using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Progression;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Commands;

/// <summary>
///     Get out of a fight through a random exit, losing experience (legacy do_flee, act.offensive.c:379-478). Wimpy
///     makes the same escape with <see cref="AttemptFlee" /> and <see cref="ApplyFleeResult" />, worded its own way.
/// </summary>
[Command("flee", Aliases = ["f"])]
public sealed class FleeCommand(IWorldState worldState, PlayerProgression progression) : ICommand
{
    public void Run(CommandContext context)
    {
        var player = context.Player;

        // Legacy: act.offensive.c:388
        if (player.Position < Position.Fighting)
        {
            context.Reply("You are in pretty bad shape, unable to flee!");
            return;
        }

        // Legacy: act.offensive.c:443
        context.Act.BroadcastToRoom(player, $"{player.Name} panics, and attempts to flee.");

        var result = AttemptFlee(player, player.RoomId);
        if (!result.Success)
        {
            // Legacy: act.offensive.c:421
            context.Reply("PANIC!  You couldn't escape!");
            return;
        }

        foreach (var line in ApplyFleeResult(player, result)) context.Reply(line);

        // Legacy: act.offensive.c:454
        context.Reply("You flee head over heels.");
        context.LookAfterwards();
    }

    /// <summary>
    ///     Attempts to flee in a random direction.
    ///     Returns FleeResult indicating success/failure and any state changes.
    /// </summary>
    public FleeResult AttemptFlee(PlayerState player, int currentRoomId)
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
            var experienceLoss = CalculateExperienceLoss(player, currentRoomId);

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
    ///     Applies the flee result to the player and world state.
    ///     Handles movement, combat cleanup, and experience loss.
    ///     Returns the experience messages for the player ("You lose N experience points."), to send before the
    ///     flee message as legacy does.
    /// </summary>
    public IReadOnlyList<string> ApplyFleeResult(PlayerState player, FleeResult result)
    {
        if (!result.Success) return [];

        // Leaving the room stops the player's fight
        worldState.Population.Move(player, result.NewRoomId);

        // Experience loss through the normal rules: never below 0, immortals exempt (legacy gain_exp)
        var loss = result.ExperienceLoss > 0
            ? progression.GainExperience(player, -result.ExperienceLoss).Messages
            : [];

        // Stop all mobs/players that were fighting us in the old room
        var oldRoom = worldState.Population.MobsIn(result.OldRoomId)
            .Concat<ICombatant>(worldState.Population.PlayersIn(result.OldRoomId));
        CombatCalculator.StopEveryoneFighting(player, oldRoom);

        return loss;
    }

    private int CalculateExperienceLoss(PlayerState player, int currentRoomId)
    {
        // Experience loss is damage done to the opponent × its level (legacy do_flee); the opponent must still be here
        var opponent = player.Fighting;
        var stillHere = opponent switch
        {
            PlayerState other => worldState.Population.PlayersIn(currentRoomId).Contains(other),
            MobInstance mob => worldState.Population.MobsIn(currentRoomId).Contains(mob),
            _ => false
        };

        if (!stillHere) return 0;
        var damageDone = opponent!.MaxHitPoints - opponent.HitPoints;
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
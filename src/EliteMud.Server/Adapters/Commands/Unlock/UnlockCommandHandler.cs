using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server.Adapters.Commands.Shared;

namespace EliteMud.Server.Adapters.Commands.Unlock;

[Command("unlock")]
internal sealed class UnlockCommandHandler : ICommandHandler
{
    private readonly IWorldState _worldState;
    private readonly Things _things;
    private readonly ActMessenger _act;

    public UnlockCommandHandler(
        IWorldState worldState,
        Things things,
        ActMessenger act)
    {
        _act = act;
        _worldState = worldState;
        _things = things;
    }

    public async ValueTask<CommandOutcome> HandleAsync(
        CommandRequest command,
        ConnectionContext context,
        CancellationToken cancellationToken)
    {
        var argument = command.Argument ?? string.Empty;

        if (string.IsNullOrWhiteSpace(argument))
        {
            await context.Session.SendLineAsync("Unlock what?", cancellationToken);
            return CommandOutcome.Continue;
        }

        // Try to find a door first
        var doorResult = DoorFinder.FindDoor(_worldState, context.Player, argument);
        
        if (doorResult.Found && doorResult.Direction.HasValue && doorResult.Exit != null)
        {
            return await HandleDoorUnlock(context, doorResult.Direction.Value, doorResult.Exit, cancellationToken);
        }

        // Not a door, try to find a container in inventory or room
        var around = _things.SeenBy(context.Player);
        var container = ThingName.Parse(argument)?.OneIn(around.Carried, around.OnTheFloor);
        
        if (container is null)
        {
            // If we tried to find a door and it had an error message, use that
            if (doorResult.ErrorMessage != null)
            {
                await context.Session.SendLineAsync(doorResult.ErrorMessage, cancellationToken);
            }
            else
            {
                await context.Session.SendLineAsync($"You don't see that here.", cancellationToken);
            }
            return CommandOutcome.Continue;
        }

        // Check if it's actually a container
        if (container.Definition.Details?.Container is null)
        {
            await context.Session.SendLineAsync($"That's not a container.", cancellationToken);
            return CommandOutcome.Continue;
        }

        var containerDetails = container.Definition.Details.Container;

        // Check if container is closed at all
        if (!container.IsClosed)
        {
            await context.Session.SendLineAsync("Silly - it ain't even closed!", cancellationToken);
            return CommandOutcome.Continue;
        }

        // Check if container can be unlocked (has a key)
        if (containerDetails.KeyId < 0)
        {
            await context.Session.SendLineAsync("Odd - you can't seem to find a keyhole.", cancellationToken);
            return CommandOutcome.Continue;
        }

        // Check if player has the key
        if (!HasKey(context.Player, containerDetails.KeyId))
        {
            await context.Session.SendLineAsync($"You don't seem to have the proper key.", cancellationToken);
            return CommandOutcome.Continue;
        }

        // Check if already unlocked
        if (!container.IsLocked)
        {
            await context.Session.SendLineAsync("Oh.. it wasn't locked, after all.", cancellationToken);
            return CommandOutcome.Continue;
        }

        // Unlock the container
        container.IsLocked = false;

        await context.Session.SendLineAsync("*Click*", cancellationToken);

        _act.RoomIsTold(context.Player, "$n unlocks $p.", container.Definition);

        return CommandOutcome.Continue;
    }
    
    /// <summary>
    /// Handle unlocking a door.
    /// Legacy: do_unlock() in act.movement.c for doors
    /// </summary>
    private async ValueTask<CommandOutcome> HandleDoorUnlock(
        ConnectionContext context,
        Direction direction,
        ExitDefinition exit,
        CancellationToken cancellationToken)
    {
        // Check if it's actually a door
        if (!exit.IsDoor)
        {
            await context.Session.SendLineAsync("That's absurd.", cancellationToken);
            return CommandOutcome.Continue;
        }
        
        // Get current door state
        var doorState = _worldState.GetDoorState(context.Player.RoomId, direction);
        if (doorState == null)
        {
            await context.Session.SendLineAsync("That's absurd.", cancellationToken);
            return CommandOutcome.Continue;
        }
        
        // Check if door has a keyhole
        if (exit.KeyId == null || exit.KeyId < 0)
        {
            await context.Session.SendLineAsync("There does not seem to be any keyholes.", cancellationToken);
            return CommandOutcome.Continue;
        }
        
        // Check if player has the key
        if (!HasKey(context.Player, exit.KeyId.Value))
        {
            await context.Session.SendLineAsync("You don't have the proper key.", cancellationToken);
            return CommandOutcome.Continue;
        }
        
        // Check if already unlocked
        if (!doorState.IsLocked)
        {
            await context.Session.SendLineAsync("It's already unlocked!", cancellationToken);
            return CommandOutcome.Continue;
        }
        
        // Unlock the door (updates both sides)
        _worldState.SetDoorState(context.Player.RoomId, direction, isClosed: doorState.IsClosed, isLocked: false);
        
        // Send success message
        await context.Session.SendLineAsync("*Click*", cancellationToken);
        
        // TODO: Notify room when act() system is fully implemented
        // Legacy: act("$n unlocks the $F.", FALSE, ch, 0, EXIT(ch, door)->keyword, TO_ROOM);
        
        return CommandOutcome.Continue;
    }
    
    /// <summary>
    /// Check if player has a key with the specified object ID in their inventory, seen or not.
    /// Legacy: has_key() function
    /// </summary>
    private bool HasKey(PlayerState player, int keyId)
    {
        if (keyId < 0) return false;
        
        return _things.Around(player).Carried.Any(obj => obj.Definition.Id == keyId);
    }
}

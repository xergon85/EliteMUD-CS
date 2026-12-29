using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Commands.Shout;
using EliteMud.Application.World;
using EliteMud.Server.Adapters.Commands.Shared;

namespace EliteMud.Server.Adapters.Commands.Shout;

[Command("shout", Aliases = new[] { "yell" }, DuringWait = true)]
internal sealed class ShoutCommandHandler : ICommandHandler
{
    private readonly ActMessenger _act;
    private readonly IWorldState _worldState;
    private readonly ShoutHandler _shoutHandler;

    public ShoutCommandHandler(ActMessenger act, IWorldState worldState)
    {
        _act = act;
        _worldState = worldState;
        _shoutHandler = new ShoutHandler();
    }

    public async ValueTask<CommandOutcome> HandleAsync(
        CommandRequest command,
        ConnectionContext context,
        CancellationToken cancellationToken)
    {
        var result = _shoutHandler.Handle(context.Player, command.Argument);

        // Handle history request (legacy feature - not implemented yet)
        if (result.IsHistoryRequest)
        {
            await context.Session.SendLineAsync("Shout history not implemented yet.", cancellationToken);
            return CommandOutcome.Continue;
        }

        // Send message to sender
        await context.Session.SendLineAsync(result.Message, cancellationToken);

        if (!result.Success || string.IsNullOrWhiteSpace(result.BroadcastMessage))
        {
            return CommandOutcome.Continue;
        }

        // Get sender's zone ID
        var senderRoom = _worldState.World.Rooms.GetValueOrDefault(context.Player.RoomId);
        if (senderRoom == null)
        {
            return CommandOutcome.Continue;
        }

        var senderZoneId = senderRoom.ZoneId;

        // Broadcast to all players in the same zone
        var zone = _worldState.Population.Players.Where(player =>
            _worldState.World.Rooms.GetValueOrDefault(player.RoomId) is { } room && room.ZoneId == senderZoneId);
        _act.OthersAreTold(context.Player, result.BroadcastMessage, result.Text, zone);

        return CommandOutcome.Continue;
    }
}

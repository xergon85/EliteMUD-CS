using EliteMud.Application.Commands.Gossip;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Server.Adapters.Commands.Shared;

namespace EliteMud.Server.Adapters.Commands.Gossip;

[Command("gossip", Aliases = new[] { "gos" }, DuringWait = true)]
internal sealed class GossipCommandHandler : ICommandHandler
{
    private readonly IWorldState _worldState;
    private readonly ActMessenger _act;
    private readonly GossipHandler _gossipHandler;

    public GossipCommandHandler(IWorldState worldState, ActMessenger act)
    {
        _worldState = worldState;
        _act = act;
        _gossipHandler = new GossipHandler();
    }

    public async ValueTask<CommandOutcome> HandleAsync(
        CommandRequest command,
        ConnectionContext context,
        CancellationToken cancellationToken)
    {
        var result = _gossipHandler.Handle(command.Argument);

        // Handle history request (legacy feature - not implemented yet)
        if (result.IsHistoryRequest)
        {
            await context.Session.SendLineAsync("Gossip history not implemented yet.", cancellationToken);
            return CommandOutcome.Continue;
        }

        // Send message to sender
        await context.Session.SendLineAsync(result.Message, cancellationToken);

        if (!result.Success || string.IsNullOrWhiteSpace(result.BroadcastMessage))
        {
            return CommandOutcome.Continue;
        }

        // Broadcast to all connected players (global channel)
        _act.OthersAreTold(context.Player, result.BroadcastMessage, result.Text, _worldState.Population.Players);

        return CommandOutcome.Continue;
    }
}

using EliteMud.Application.Commands.Get;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Server.Adapters.Commands.Shared;
using Microsoft.Extensions.Logging;

namespace EliteMud.Server.Adapters.Commands.Get;

[Command("get", Aliases = new[] { "take" })]
internal sealed class GetCommandHandler : ICommandHandler
{
    private readonly GetHandler _getHandler;
    private readonly ActMessenger _act;

    public GetCommandHandler(
        IWorldState worldState,
        Things things,
        ActMessenger act,
        ILogger<GetHandler> getLog)
    {
        _getHandler = new GetHandler(worldState, things, getLog);
        _act = act;
    }
    public async ValueTask<CommandOutcome> HandleAsync(
        CommandRequest command,
        ConnectionContext context,
        CancellationToken cancellationToken)
    {
        var result = _getHandler.Handle(context.Player, command.Argument ?? string.Empty);

        if (!result.Success)
        {
            await context.Session.SendLineAsync(result.Message, cancellationToken);
            return CommandOutcome.Continue;
        }

        foreach (var (obj, containerName) in result.Taken)
        {
            if (containerName is not null)
            {
                // Getting from container: "You get $p from the corpse."
                _act.ToChar(context.Player, "You get $p from the $t.", obj: obj, textArg: containerName);

                _act.RoomSees(context.Player, "$n gets $p from the $t.", obj: obj, textArg: containerName);
            }
            else
            {
                // Getting from room: "You get $p."
                _act.ToChar(context.Player, "You get $p.", obj: obj);

                _act.RoomSees(context.Player, "$n gets $p.", obj: obj);
            }
        }

        return CommandOutcome.Continue;
    }
}

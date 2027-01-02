using EliteMud.Application.Commands.Drop;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Server.Adapters.Commands.Shared;

namespace EliteMud.Server.Adapters.Commands.Drop;

[Command("drop")]
internal sealed class DropCommandHandler : ICommandHandler
{
    private readonly DropHandler _dropHandler;
    private readonly ActMessenger _act;

    public DropCommandHandler(
        IWorldState worldState,
        Things things,
        ActMessenger act)
    {
        _dropHandler = new DropHandler(worldState, things);
        _act = act;
    }
    public async ValueTask<CommandOutcome> HandleAsync(
        CommandRequest command,
        ConnectionContext context,
        CancellationToken cancellationToken)
    {
        var result = _dropHandler.Handle(context.Player, command.Argument ?? string.Empty);

        if (!result.Success)
        {
            await context.Session.SendLineAsync(result.Message, cancellationToken);
            return CommandOutcome.Continue;
        }

        if (result.RoomIsTold is { } told)
        {
            _act.ToChar(context.Player, result.Message);
            _act.RoomIsTold(context.Player, told);
        }

        foreach (var obj in result.Objects ?? [])
        {
            _act.ToChar(context.Player, "you drop $p.", obj);

            _act.RoomSees(context.Player, "$n drops $p.", obj);
        }

        return CommandOutcome.Continue;
    }
}

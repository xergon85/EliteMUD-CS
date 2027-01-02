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

    public ValueTask<CommandOutcome> HandleAsync(
        CommandRequest command,
        ConnectionContext context,
        CancellationToken cancellationToken)
    {
        var result = _dropHandler.Handle(context.Player, command.Argument ?? string.Empty);
        foreach (var answer in result.Answers)
        {
            _act.Reply(context.Player, answer);
        }

        if (result.RoomIsTold is { } told)
        {
            _act.RoomIsTold(context.Player, told);
        }

        return ValueTask.FromResult(CommandOutcome.Continue);
    }
}

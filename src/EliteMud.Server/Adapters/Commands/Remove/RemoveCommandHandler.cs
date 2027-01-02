using EliteMud.Application.Characters;
using EliteMud.Application.Commands.Remove;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Server.Adapters.Commands.Shared;

namespace EliteMud.Server.Adapters.Commands.Remove;

[Command("remove", Aliases = new[] { "remove", "rem" })]
internal sealed class RemoveCommandHandler : ICommandHandler
{
    private readonly RemoveHandler _removeHandler;
    private readonly ActMessenger _act;

    public RemoveCommandHandler(
        IWorldState worldState,
        Things things,
        CarryLimits limits,
        ActMessenger act)
    {
        _removeHandler = new RemoveHandler(worldState, things, limits);
        _act = act;
    }

    public ValueTask<CommandOutcome> HandleAsync(
        CommandRequest command,
        ConnectionContext context,
        CancellationToken cancellationToken)
    {
        foreach (var answer in _removeHandler.Handle(context.Player, command.Argument ?? string.Empty).Answers)
        {
            _act.Reply(context.Player, answer);
        }

        return ValueTask.FromResult(CommandOutcome.Continue);
    }
}

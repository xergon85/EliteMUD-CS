using EliteMud.Application.Characters;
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
        CarryLimits limits,
        ActMessenger act,
        ILogger<GetHandler> getLog)
    {
        _getHandler = new GetHandler(worldState, things, limits, getLog);
        _act = act;
    }

    public ValueTask<CommandOutcome> HandleAsync(
        CommandRequest command,
        ConnectionContext context,
        CancellationToken cancellationToken)
    {
        foreach (var answer in _getHandler.Handle(context.Player, command.Argument ?? string.Empty).Answers)
        {
            _act.Reply(context.Player, answer);
        }

        return ValueTask.FromResult(CommandOutcome.Continue);
    }
}

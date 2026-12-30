using EliteMud.Application.Commands.Put;
using EliteMud.Application.Commands.Shared;
using EliteMud.Server.Adapters.Commands.Shared;

namespace EliteMud.Server.Adapters.Commands.Put;

[Command("put")]
internal sealed class PutCommandHandler : ICommandHandler
{
    private readonly PutHandler _putHandler;
    private readonly ActMessenger _act;

    public PutCommandHandler(Things things, ActMessenger act)
    {
        _putHandler = new PutHandler(things);
        _act = act;
    }

    public ValueTask<CommandOutcome> HandleAsync(
        CommandRequest command,
        ConnectionContext context,
        CancellationToken cancellationToken)
    {
        foreach (var answer in _putHandler.Handle(context.Player, command.Argument ?? string.Empty).Answers)
        {
            _act.Reply(context.Player, answer);
        }

        return ValueTask.FromResult(CommandOutcome.Continue);
    }
}

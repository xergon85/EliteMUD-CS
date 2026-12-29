using EliteMud.Application.Commands.Reply;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Session;
using EliteMud.Application.World;
using EliteMud.Server.Adapters.Commands.Shared;

namespace EliteMud.Server.Adapters.Commands.Reply;

[Command("reply", DuringWait = true)]
internal sealed class ReplyCommandHandler : ICommandHandler
{
    private readonly IWorldState _worldState;
    private readonly ICharacterOutput _output;
    private readonly ActMessenger _act;
    private readonly ReplyHandler _replyHandler;

    public ReplyCommandHandler(IWorldState worldState, ICharacterOutput output, ActMessenger act)
    {
        _worldState = worldState;
        _output = output;
        _act = act;
        _replyHandler = new ReplyHandler(output);
    }

    public async ValueTask<CommandOutcome> HandleAsync(
        CommandRequest command,
        ConnectionContext context,
        CancellationToken cancellationToken)
    {
        var result = _replyHandler.Handle(context.Player, _worldState.Population, command.Argument);

        // Send message to sender
        if (result.Message != null)
        {
            await context.Session.SendLineAsync(result.Message, cancellationToken);
        }

        if (result.Notice != null)
        {
            _act.ToChar(context.Player, result.Notice, result.Recipient);
        }

        if (!result.Success)
        {
            return CommandOutcome.Continue;
        }

        // Send message to recipient
        if (result.Recipient != null)
        {
            _output.SendLine(result.Recipient, result.RecipientMessage!);

            // Track last tell sender for subsequent replies
            result.Recipient.LastTellSender = context.Player;
        }

        return CommandOutcome.Continue;
    }
}

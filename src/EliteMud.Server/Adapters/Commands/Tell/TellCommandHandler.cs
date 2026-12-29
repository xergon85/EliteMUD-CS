using EliteMud.Application.Characters;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Commands.Tell;
using EliteMud.Application.Session;
using EliteMud.Server.Adapters.Commands.Shared;

namespace EliteMud.Server.Adapters.Commands.Tell;

[Command("tell", DuringWait = true)]
internal sealed class TellCommandHandler : ICommandHandler
{
    private readonly Visible _visible;
    private readonly ICharacterOutput _output;
    private readonly ActMessenger _act;
    private readonly TellHandler _tellHandler;

    public TellCommandHandler(Visible visible, ICharacterOutput output, ActMessenger act)
    {
        _visible = visible;
        _output = output;
        _act = act;
        _tellHandler = new TellHandler(output);
    }

    public async ValueTask<CommandOutcome> HandleAsync(
        CommandRequest command,
        ConnectionContext context,
        CancellationToken cancellationToken)
    {
        // Parse "tell <name> <message>" format
        var argument = command.Argument ?? string.Empty;
        var parts = argument.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        
        var recipientName = parts.Length > 0 ? parts[0] : null;
        var message = parts.Length > 1 ? parts[1] : null;

        // Find the recipient by name (case-insensitive), wherever they are
        var recipient = string.IsNullOrWhiteSpace(recipientName)
            ? null
            : _visible.InGame(context.Player).Players
                .FirstOrDefault(p => p.Name.Equals(recipientName, StringComparison.OrdinalIgnoreCase));

        var result = _tellHandler.Handle(context.Player, recipient, recipientName, message);

        // Handle history request (legacy feature - not implemented yet)
        if (result.IsHistoryRequest)
        {
            await context.Session.SendLineAsync("Tell history not implemented yet.", cancellationToken);
            return CommandOutcome.Continue;
        }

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

            // Track last tell sender for reply command
            result.Recipient.LastTellSender = context.Player;
        }

        return CommandOutcome.Continue;
    }
}

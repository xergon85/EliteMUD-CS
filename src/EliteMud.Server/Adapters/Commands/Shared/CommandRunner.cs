using System.Reflection;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Session;
using EliteMud.Server.Adapters.Commands.Look;

namespace EliteMud.Server.Adapters.Commands.Shared;

/// <summary>
/// Lets the router run an <see cref="ICommand"/> next to the commands that still have a handler of their own here.
/// </summary>
internal sealed class CommandRunner : ICommandHandler
{
    private readonly ICommand _command;
    private readonly ActMessenger _act;
    private readonly ICharacterOutput _output;
    private readonly ConnectionRegistry _connections;
    private readonly LookCommandHandler _lookHandler;

    public CommandRunner(
        ICommand command,
        ActMessenger act,
        ICharacterOutput output,
        ConnectionRegistry connections,
        LookCommandHandler lookHandler)
    {
        _command = command;
        _act = act;
        _output = output;
        _connections = connections;
        _lookHandler = lookHandler;
    }

    public CommandAttribute? Definition => _command.GetType().GetCustomAttribute<CommandAttribute>();

    public async ValueTask<CommandOutcome> HandleAsync(
        CommandRequest command,
        ConnectionContext context,
        CancellationToken cancellationToken)
    {
        var commandContext = new CommandContext(context.Player, command.Argument, _act, _output);
        _command.Run(commandContext);

        foreach (var character in commandContext.LookingAfterwards)
        {
            if (_connections.Find(character) is { } connection)
            {
                await _lookHandler.HandleAsync(new CommandRequest("look", null, null), connection, cancellationToken);
            }
        }

        return CommandOutcome.Continue;
    }
}

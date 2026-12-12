using EliteMud.Application.Commands.Shared;
using EliteMud.Server.Adapters.Commands.NoOp;

namespace EliteMud.Server.Adapters.Commands.Shared;

internal sealed class CommandRouter
{
    private readonly Dictionary<string, ICommandHandler> _handlersByVerb;
    private readonly HashSet<string> _adminVerbs = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _duringWaitVerbs = new(StringComparer.OrdinalIgnoreCase);
    private readonly ICommandHandler? _emptyCommandHandler;
    private readonly AdminPolicy _adminPolicy;
    private readonly CommandParser _parser = new();

    public CommandRouter(IEnumerable<ICommandHandler> handlers, AdminPolicy adminPolicy)
    {
        _adminPolicy = adminPolicy;
        _handlersByVerb = new Dictionary<string, ICommandHandler>(StringComparer.OrdinalIgnoreCase);

        foreach (var handler in handlers)
        {
            // Special case: NoOpCommandHandler handles empty commands (user presses Enter)
            if (handler is NoOpCommandHandler)
            {
                _emptyCommandHandler = handler;
                continue;
            }

            var attribute = handler.Definition;
            if (attribute == null) continue;
            // Register primary command name
            _handlersByVerb[attribute.Name] = handler;

            // Register all aliases
            foreach (var alias in attribute.Aliases)
            {
                _handlersByVerb[alias] = handler;
            }

            if (attribute.Admin)
            {
                _adminVerbs.Add(attribute.Name);
                _adminVerbs.UnionWith(attribute.Aliases);
            }

            if (attribute.DuringWait)
            {
                _duringWaitVerbs.Add(attribute.Name);
                _duringWaitVerbs.UnionWith(attribute.Aliases);
            }
        }
    }

    /// <summary>
    /// Handles what a player typed. Their aliases are translated here, before the command is looked up, so no command
    /// knows about them.
    /// </summary>
    public async ValueTask<CommandOutcome> HandleLineAsync(
        string typed,
        ConnectionContext context,
        CancellationToken cancellationToken)
    {
        var line = context.Player.Aliases.Expand(typed);
        if (line == null)
        {
            await context.Session.SendLineAsync(
                "***Command line too long - alias not replaced.", cancellationToken);
        }

        return await HandleAsync(_parser.Parse(line ?? typed), context, cancellationToken);
    }

    /// <summary>
    /// Whether what a player typed has to wait until their wait is over: everything but the commands marked
    /// <see cref="CommandAttribute.DuringWait"/>, also when an alias stands for one.
    /// </summary>
    public bool Waits(string typed, ConnectionContext context) =>
        !_duringWaitVerbs.Contains(_parser.Parse(context.Player.Aliases.Expand(typed) ?? typed).Verb);

    public async ValueTask<CommandOutcome> HandleAsync(
        CommandRequest command,
        ConnectionContext context,
        CancellationToken cancellationToken)
    {
        // Handle empty command (user pressed Enter)
        if (string.IsNullOrEmpty(command.Verb))
        {
            return _emptyCommandHandler != null
                ? await _emptyCommandHandler.HandleAsync(command, context, cancellationToken)
                : CommandOutcome.Continue;
        }

        // Admin commands don't exist for other players: same reply as an unknown command
        if (_adminVerbs.Contains(command.Verb) && !_adminPolicy.IsAdmin(context))
        {
            return CommandOutcome.Unknown;
        }

        // Handle normal commands
        if (_handlersByVerb.TryGetValue(command.Verb, out var handler))
        {
            return await handler.HandleAsync(command, context, cancellationToken);
        }

        return CommandOutcome.Unknown;
    }
}

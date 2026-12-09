using System.Reflection;
using EliteMud.Application.Commands.Shared;

namespace EliteMud.Server.Adapters.Commands.Shared;

/// <summary>
/// Command handler interface - now purely attribute-driven.
/// Use [Command("name", Aliases = [...])] on the implementation class.
/// </summary>
internal interface ICommandHandler
{
    /// <summary>
    /// The names this answers to, or null for none. A handler that wraps a command or skill gives the wrapped one's.
    /// </summary>
    CommandAttribute? Definition => GetType().GetCustomAttribute<CommandAttribute>();

    ValueTask<CommandOutcome> HandleAsync(
        CommandRequest command,
        ConnectionContext context,
        CancellationToken cancellationToken);
}

using EliteMud.Application.Commands.Look;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Session;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server.Adapters.Commands.Shared;

namespace EliteMud.Server.Adapters.Commands.Examine;

[Command("examine", Aliases = new[] { "ex", "exa" }, DuringWait = true)]
internal sealed class ExamineCommandHandler : ICommandHandler
{
    private readonly LookHandler _lookHandler;

    public ExamineCommandHandler(
        IWorldState worldState, Things things, RulesContent rules, ICharacterOutput output)
    {
        _lookHandler = new LookHandler(worldState, things, rules, output);
    }
    public async ValueTask<CommandOutcome> HandleAsync(
        CommandRequest command,
        ConnectionContext context,
        CancellationToken cancellationToken)
    {
        if (context.Player.Position > Position.Sleeping && Blindness.Is(context.Player))
        {
            await context.Session.SendLineAsync(LookHandler.Blinded, cancellationToken);
            return CommandOutcome.Continue;
        }

        foreach (var line in _lookHandler.Examine(context.Player, command.Argument ?? string.Empty))
        {
            await context.Session.SendLineAsync(line, cancellationToken);
        }

        return CommandOutcome.Continue;
    }
}

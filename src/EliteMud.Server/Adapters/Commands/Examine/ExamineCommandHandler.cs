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
    private readonly ActMessenger _act;

    public ExamineCommandHandler(
        IWorldState worldState, Things things, RulesContent rules, ICharacterOutput output, ActMessenger act)
    {
        _act = act;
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

        // Examine is just an alias for "look <target>"
        var result = _lookHandler.HandleLookAt(context.Player, command.Argument ?? string.Empty);
        await context.SendLookAtAsync(_act, result, cancellationToken);
        return CommandOutcome.Continue;
    }
}

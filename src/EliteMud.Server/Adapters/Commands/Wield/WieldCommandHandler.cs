using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Commands.Wield;
using EliteMud.Application.World;
using EliteMud.Server.Adapters.Commands.Shared;

namespace EliteMud.Server.Adapters.Commands.Wield;

[Command("wield")]
internal sealed class WieldCommandHandler : ICommandHandler
{
    private readonly WieldHandler _wieldHandler;
    private readonly ActMessenger _act;

    public WieldCommandHandler(
        IWorldState worldState,
        Things things,
        ActMessenger act)
    {
        _wieldHandler = new WieldHandler(worldState, things);
        _act = act;
    }
    public ValueTask<CommandOutcome> HandleAsync(
        CommandRequest command,
        ConnectionContext context,
        CancellationToken cancellationToken)
    {
        var result = _wieldHandler.Handle(context.Player, command.Argument ?? string.Empty);

        // Success - item equipped
        if (result.Object is not null)
        {
            context.SendEquipMessage(_act, "You wield $p.", "$n wields $p.", result.Object);
        }
        else if (result.Refusal is not null)
        {
            _act.Reply(context.Player, result.Refusal);
        }

        return ValueTask.FromResult(CommandOutcome.Continue);
    }
}

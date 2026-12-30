using EliteMud.Application.Commands.Hold;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Server.Adapters.Commands.Shared;

namespace EliteMud.Server.Adapters.Commands.Hold;

[Command("hold")]
internal sealed class HoldCommandHandler : ICommandHandler
{
    private readonly HoldHandler _holdHandler;
    private readonly ActMessenger _act;

    public HoldCommandHandler(
        IWorldState worldState,
        Things things,
        ActMessenger act)
    {
        _holdHandler = new HoldHandler(worldState, things);
        _act = act;
    }
    public ValueTask<CommandOutcome> HandleAsync(
        CommandRequest command,
        ConnectionContext context,
        CancellationToken cancellationToken)
    {
        var result = _holdHandler.Handle(context.Player, command.Argument ?? string.Empty);

        // Success - item equipped
        if (result.Object is not null)
        {
            context.SendEquipMessage(_act, "You grab $p.", "$n grabs $p.", result.Object);
        }
        else if (result.Refusal is not null)
        {
            _act.Reply(context.Player, result.Refusal);
        }

        return ValueTask.FromResult(CommandOutcome.Continue);
    }
}

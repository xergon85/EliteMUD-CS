using EliteMud.Application.Characters;
using EliteMud.Application.Combat;
using EliteMud.Application.Commands.Shared;
using EliteMud.Server.Adapters.Commands.Shared;

namespace EliteMud.Server.Adapters.Commands.Quit;

[Command("quit")]
internal sealed class QuitCommandHandler(CombatDamage damage, ActMessenger act) : ICommandHandler
{
    public async ValueTask<CommandOutcome> HandleAsync(
        CommandRequest command,
        ConnectionContext context,
        CancellationToken cancellationToken)
    {
        var player = context.Player;

        // Legacy do_quit (act.other.c): quitting is no way out of dying, but a way to end it. Asked before the fight, since
        // a mob that attacks someone dying becomes their opponent until its first hit
        if (Dying.Is(player))
        {
            await context.Session.SendLineAsync("You die before your time...", cancellationToken);

            var room = player.RoomId; // the death takes them out of it
            foreach (var message in damage.HurtSelf(player, Dying.DamageToDie(player)).Messages)
            {
                act.Send(player, message, room);
            }

            // Not a quit: the death has ended their time in the game already, and leads elsewhere
            return CommandOutcome.Continue;
        }

        // Legacy: no quitting in the middle of a fight. Legacy checks the fighting position, which lets a player knocked to
        // the ground mid-fight quit and escape; here any fight counts
        if (player.Fighting != null)
        {
            await context.Session.SendLineAsync("No way!  You're fighting for your life!", cancellationToken);
            return CommandOutcome.Continue;
        }

        await context.Session.SendLineAsync("Goodbye!", cancellationToken);
        return CommandOutcome.Disconnect;
    }
}

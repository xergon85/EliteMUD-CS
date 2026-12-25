using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Session;
using EliteMud.Game;

namespace EliteMud.Application.Commands.Tell;

public sealed class TellHandler(ICharacterOutput output, ActMessageService act)
{
    /// <summary>The answer to a tell or a reply to someone without a connection (act.comm.c:249, :287).</summary>
    public const string Linkless = "$E's linkless at the moment.";

    /// <summary>What the sender also reads when the one they tell has been idle for long (act.comm.c:204).</summary>
    private const string Idle = "$N has been idle for more than 5 ticks and may not respond.";

    private const int IdleHoursBeforeNotice = 5;

    public TellResult Handle(PlayerState sender, PlayerState? recipient, string? recipientName, string? message)
    {
        // Check if both recipient and message are provided
        if (string.IsNullOrWhiteSpace(recipientName) || string.IsNullOrWhiteSpace(message))
        {
            return TellResult.ShowHistory();
        }

        // Check if recipient was found
        if (recipient == null)
        {
            return TellResult.Failed("No such player around.");
        }

        if (!output.IsConnected(recipient))
        {
            return TellResult.Failed(act.FormatMessage(Linkless, sender, victim: recipient).TrimEnd());
        }

        var trimmedMessage = message.Trim();
        var senderMessage = $"#bYou tell {recipient.Name} '{trimmedMessage}#b'#N";
        var recipientMessage = $"#b{sender.Name} tells you '{trimmedMessage}#b'#N";

        var notice = recipient.IdleHours > IdleHoursBeforeNotice
            ? act.FormatMessage(Idle, sender, victim: recipient).TrimEnd()
            : null;

        return TellResult.Succeeded(senderMessage, recipientMessage, recipient, notice);
    }
}

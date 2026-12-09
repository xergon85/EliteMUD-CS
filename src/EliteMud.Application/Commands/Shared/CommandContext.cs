using EliteMud.Application.Session;
using EliteMud.Game;

namespace EliteMud.Application.Commands.Shared;

/// <summary>One typed command: who typed it, what came after the verb, and how to answer.</summary>
public sealed class CommandContext
{
    private readonly ICharacterOutput _output;

    public CommandContext(PlayerState player, string? argument, ActMessenger act, ICharacterOutput output)
    {
        Player = player;
        Argument = argument ?? string.Empty;
        Act = act;
        _output = output;
    }

    public PlayerState Player { get; }

    /// <summary>The rest of the line after the verb; empty if there was none.</summary>
    public string Argument { get; }

    /// <summary>Messages to the room or a victim.</summary>
    public ActMessenger Act { get; }

    /// <summary>Whether the player is to be shown their room when the command is done.</summary>
    public bool LooksAfterwards { get; private set; }

    /// <summary>A line to the player who typed the command.</summary>
    public void Reply(string line) => _output.SendLine(Player, line);

    /// <summary>Text to the player as it is, without a line ending of its own.</summary>
    public void Send(string text) => _output.Send(Player, text);

    /// <summary>Show the player the room they are in, after everything the command says.</summary>
    public void LookAfterwards() => LooksAfterwards = true;
}

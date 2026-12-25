using System.Text;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Session;
using EliteMud.Game;

namespace EliteMud.Tests.Commands;

/// <summary>
/// Runs a command that only answers the character who gave it, without a connection. For what others see, use
/// <see cref="EliteMud.Tests.Server.TestGame"/>.
/// </summary>
internal static class TestCommand
{
    /// <summary>For a command that asks who has a connection: everyone does.</summary>
    public static ICharacterOutput EveryoneConnected => new Output();

    /// <summary>What the character is told, with the game's #X color codes and "\n" after each line.</summary>
    public static string Run(ICommand command, ICombatant actor, string? argument = null, ActMessenger? act = null)
    {
        var output = new Output();
        command.Run(new CommandContext(actor, argument, act!, output));
        return output.Text.ToString().ReplaceLineEndings("\n");
    }

    private sealed class Output : ICharacterOutput
    {
        public StringBuilder Text { get; } = new();

        public bool IsConnected(ICombatant character) => true;

        public void Send(ICombatant character, string text) => Text.Append(text);

        public void SendLine(ICombatant character, string text) => Text.Append(text).Append('\n');
    }
}

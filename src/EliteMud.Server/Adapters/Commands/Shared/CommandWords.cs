using System.Reflection;
using EliteMud.Application.Commands.Shared;

namespace EliteMud.Server.Adapters.Commands.Shared;

/// <summary>
/// The words the game's own commands answer to, so that content can't take one of them: the router would let the last one
/// win a word in silence.
/// </summary>
internal static class CommandWords
{
    private static readonly HashSet<string> OfCommands = new[] { typeof(ICommand).Assembly, typeof(CommandWords).Assembly }
        .SelectMany(assembly => assembly.GetTypes())
        .Select(type => type.GetCustomAttribute<CommandAttribute>())
        .OfType<CommandAttribute>()
        .SelectMany(command => command.Aliases.Append(command.Name))
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether typing it already does something: a command, or a way to walk ("north", and "go north").</summary>
    public static bool IsTaken(string word) =>
        OfCommands.Contains(word)
        || new CommandParser().Parse($"{word} north").Verb is var verb
        && !string.Equals(verb, word, StringComparison.OrdinalIgnoreCase);
}

namespace EliteMud.Application.Commands.Shared;

/// <summary>Takes words from what was typed after the verb.</summary>
public static class ArgumentReader
{
    /// <summary>Words that don't count, as in "the gate" (legacy fill, interpreter.c:643).</summary>
    private static readonly string[] FillWords = ["in", "from", "with", "the", "on", "at", "to"];

    /// <summary>The first two words that count, in lower case; empty if there are none. Legacy: two_arguments()</summary>
    public static (string First, string Second) TwoWords(string argument)
    {
        var words = argument.ToLowerInvariant()
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Where(word => !FillWords.Contains(word))
            .ToArray();
        return (words.ElementAtOrDefault(0) ?? string.Empty, words.ElementAtOrDefault(1) ?? string.Empty);
    }
}

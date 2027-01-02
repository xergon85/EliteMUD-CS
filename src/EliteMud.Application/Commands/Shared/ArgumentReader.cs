using System.Globalization;

namespace EliteMud.Application.Commands.Shared;

/// <summary>Takes words from what was typed after the verb.</summary>
public static class ArgumentReader
{
    /// <summary>Words that don't count, as in "the gate" (legacy fill, interpreter.c:643).</summary>
    private static readonly string[] FillWords = ["in", "from", "with", "the", "on", "at", "to"];

    /// <summary>The first two words that count, in lower case; empty if there are none. Legacy: two_arguments()</summary>
    public static (string First, string Second) TwoWords(string argument)
    {
        var words = Words(argument);
        return (words.ElementAtOrDefault(0) ?? string.Empty, words.ElementAtOrDefault(1) ?? string.Empty);
    }

    /// <summary>All the words that count, in lower case.</summary>
    public static IReadOnlyList<string> Words(string argument) => argument.ToLowerInvariant()
        .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
        .Where(word => !FillWords.Contains(word))
        .ToArray();

    /// <summary>
    /// The number a word is, or null for one that isn't only digits, such as "-5". One too large to hold is the largest
    /// there is. Legacy: is_number(), interpreter.c:1056
    /// </summary>
    public static long? Number(string word)
    {
        if (word.Length == 0 || !word.All(char.IsAsciiDigit))
        {
            return null;
        }

        return long.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : long.MaxValue;
    }

    /// <summary>Whether the word after a number means gold coins: "coins", "coin" or "gold", in lower case.</summary>
    public static bool MeansCoins(string word) => word is "coins" or "coin" or "gold";
}

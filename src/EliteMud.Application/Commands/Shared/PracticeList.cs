using EliteMud.Game;

namespace EliteMud.Application.Commands.Shared;

/// <summary>
/// What `skills` and `spells` show (legacy practices, spec_procs.c:281): a heading, then two entries to a line.
/// </summary>
internal static class PracticeList
{
    /// <summary>
    /// What `skills i` and `spells i` say: legacy's lists of what your class learns need the class tables (#27).
    /// </summary>
    public const string NoClassList = "What your class learns can't be shown yet.";

    /// <summary>Legacy looks at the first letter only: `skills i`, `skills info`.</summary>
    public static bool AsksForTheClassList(CommandContext context) =>
        context.Argument.TrimStart().StartsWith("i", StringComparison.OrdinalIgnoreCase);

    public static void Show(CommandContext context, string heading, IReadOnlyList<string> entries)
    {
        context.Reply($"#w{heading}#N");
        for (var i = 0; i < entries.Count; i += 2)
        {
            context.Reply(i + 1 < entries.Count ? $"{entries[i]} | {entries[i + 1]}" : entries[i]);
        }
    }

    public static string AbilityName(string name, AbilityStatus status)
    {
        const int width = 20;
        if (status == AbilityStatus.Active)
        {
            return $"#r{name,-width}";
        }

        return $"#r{name}#R*#r{new string(' ', Math.Max(0, width - name.Length - 1))}";
    }

    /// <summary>
    /// How well, as the word and the number: "(Superb) 100%". Legacy how_good (spec_procs.c:67) shows the word only.
    /// </summary>
    public static string HowGood(int percent, int width) => $"#b{Word(percent).PadLeft(width)} {percent,3}%#N";

    private static string Word(int percent) => percent switch
    {
        <= 10 => "(awful)",
        <= 20 => "(poor)",
        <= 40 => "(bad)",
        <= 55 => "(average)",
        <= 70 => "(fair)",
        <= 80 => "(good)",
        <= 85 => "(very good)",
        <= 95 => "(excellent)",
        _ => "(Superb)"
    };
}

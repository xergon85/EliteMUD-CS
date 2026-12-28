using System.Text.RegularExpressions;

namespace EliteMud.Game;

/// <summary>
/// Utility for cleaning legacy text strings.
/// Removes newlines, carriage returns, tabs, and escape sequences.
/// </summary>
public static partial class TextCleaner
{
    /// <summary>
    /// Clean string by removing newlines, carriage returns, tabs.
    /// Legacy importer sometimes includes these in descriptions.
    /// </summary>
    public static string Clean(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return string.Empty;
        
        return input
            .Replace("\n", " ")
            .Replace("\r", "")
            .Replace("\t", " ")
            .Replace("\\n", " ")
            .Replace("\\r", "")
            .Replace("\\t", " ")
            .Trim();
    }

    /// <summary>
    /// Clean a short description, and begin it with a small letter when its first word is "a", "an" or "the": it is most
    /// often read inside a sentence. Legacy: db.c:1434 (mobs) and db.c:1784 (objects)
    /// </summary>
    public static string CleanShortDescription(string? input)
    {
        var text = Clean(input);
        return text.Split(' ', 2)[0].ToLowerInvariant() is "a" or "an" or "the"
            ? char.ToLowerInvariant(text[0]) + text[1..]
            : text;
    }

    /// <summary>
    /// A line with a capital first, after the color codes it begins with: "#Ra rat bites you." is "#RA rat bites you."
    /// Legacy: perform_act(), comm.c:1719
    /// </summary>
    public static string Capitalize(string line)
    {
        var first = ColorCodesAtTheStart().Match(line).Length;
        return first == line.Length
            ? line
            : line[..first] + char.ToUpperInvariant(line[first]) + line[(first + 1)..];
    }

    // The colors of EliteMud.Server's ColorTranslator: #X, and #:X for a background. "##" is a written "#", and no color
    [GeneratedRegex("^(?:#(?:[N0RGYBMCWrgybmcwe]|:[NRGYBMCWrgybmcw]))*")]
    private static partial Regex ColorCodesAtTheStart();

    /// <summary>
    /// Clean a multi-line text (room, mob and object descriptions) but keep its line breaks. Legacy text is
    /// hand-wrapped at about 75 columns, so it's shown line by line as written; joining the lines would leave
    /// the client to break one long line mid-word. Line endings become "\n" (the telnet layer sends "\r\n"),
    /// tabs become spaces, and trailing spaces and blank lines at the start and end are removed.
    /// </summary>
    public static string CleanMultiline(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return string.Empty;

        var text = input
            .Replace("\\r", "")
            .Replace("\\n", "\n")
            .Replace("\\t", " ")
            .Replace("\r", "")
            .Replace("\t", " ");
        var lines = text.Split('\n').Select(line => line.TrimEnd());
        return string.Join('\n', lines).Trim('\n');
    }
}

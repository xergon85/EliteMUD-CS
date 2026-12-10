using System.Text.RegularExpressions;

namespace EliteMud.Application.Commands.Shared;

/// <summary>When a typed name is one of someone's, or something's, names.</summary>
public static class NameRule
{
    /// <summary>Whole words only, so "door" isn't a doorman. Legacy: isname() in handler.c:69</summary>
    public static bool IsName(string name, string keywords) =>
        name.Length > 0 && Regex.IsMatch(
            keywords, $"(?<![a-z_]){Regex.Escape(name)}(?![a-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}

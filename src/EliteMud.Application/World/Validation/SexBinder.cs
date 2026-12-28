using System.Text.Json;
using EliteMud.Game;

namespace EliteMud.Application.World.Validation;

/// <summary>
/// Reads the sex a mob's content gives, once, when the mob is loaded. What is no sex is an error at its field, and the
/// mob is then Neutral, as one without the field, so the rest of it still loads.
/// </summary>
public static class SexBinder
{
    public const string UnknownSex = "Unknown sex";

    /// <param name="location">The file, mob and field</param>
    /// <param name="written">The field as the content has it; Undefined when it isn't there, which is no mistake</param>
    public static Sex Bind(string location, JsonElement written, ICollection<ContentFinding> findings)
    {
        if (written.ValueKind == JsonValueKind.Undefined)
        {
            return Sex.Neutral;
        }

        if (WrittenText.Of(written) is { } text)
        {
            foreach (var sex in Enum.GetValues<Sex>())
            {
                if (sex.ToString().Equals(text, StringComparison.OrdinalIgnoreCase))
                {
                    return sex;
                }
            }
        }

        findings.Add(new ContentFinding(ContentSeverity.Error, UnknownSex, location,
            $"{WrittenText.Shown(written)} is not a sex; it takes Male, Female or Neutral"));
        return Sex.Neutral;
    }
}

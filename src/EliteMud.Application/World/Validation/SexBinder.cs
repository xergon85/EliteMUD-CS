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

        var name = WrittenText.Of(written);
        if (name is not null && Sex.Find(name) is { } sex)
        {
            return sex;
        }

        var suggestion = name is null ? "" : ClosestName.Suggestion(name, Sex.All.Select(known => known.Name));
        findings.Add(new ContentFinding(ContentSeverity.Error, UnknownSex, location,
            $"{WrittenText.Shown(written)} is not a sex{suggestion}"));
        return Sex.Neutral;
    }
}

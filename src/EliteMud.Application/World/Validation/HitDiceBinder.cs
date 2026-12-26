using System.Text.Json;
using EliteMud.Game;

namespace EliteMud.Application.World.Validation;

/// <summary>
/// Reads the hit dice a mob's content gives, once, when the mob is loaded. What can't be read is an error at its field,
/// and the mob then has the hit dice of its level, so the rest of it still loads.
/// </summary>
public static class HitDiceBinder
{
    public const string MalformedHitDice = "Malformed hit dice";

    /// <param name="location">The file, mob and field</param>
    /// <param name="written">The field as the content has it; Undefined when it isn't there, which is no mistake</param>
    /// <returns>The hit dice, or null when there are none to use</returns>
    public static HitDice? Bind(string location, JsonElement written, ICollection<ContentFinding> findings)
    {
        if (written.ValueKind == JsonValueKind.Undefined)
        {
            return null;
        }

        var text = WrittenText.Of(written);
        // A number without quotes means the same as with them, so its digits are read as the text would be
        var readable = written.ValueKind == JsonValueKind.Number ? written.GetRawText() : text;
        if (readable is not null && HitDice.Parse(readable) is { } dice)
        {
            return dice;
        }

        findings.Add(new ContentFinding(ContentSeverity.Error, MalformedHitDice, location,
            $"{(text is null ? written.GetRawText() : $"'{text}'")} is not hit dice, such as \"60d10+10\" or \"5000\""));
        return null;
    }
}

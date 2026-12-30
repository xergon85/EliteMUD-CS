using System.Text.Json;

namespace EliteMud.Application.World.Validation;

/// <summary>
/// Reads the gold a mob's content gives, once, when the mob is loaded. What is no amount is an error at its field, and the
/// mob then has the gold of its level, so the rest of it still loads.
/// </summary>
public static class GoldBinder
{
    public const string MalformedGold = "Malformed gold";

    /// <param name="location">The file, mob and field</param>
    /// <param name="written">The field as the content has it; Undefined when it isn't there, which is no mistake</param>
    /// <returns>The gold, 0 too, or null when there is none to use</returns>
    public static int? Bind(string location, JsonElement written, ICollection<ContentFinding> findings)
    {
        if (written.ValueKind == JsonValueKind.Undefined)
        {
            return null;
        }

        if (written.ValueKind == JsonValueKind.Number && written.TryGetInt32(out var gold) && gold >= 0)
        {
            return gold;
        }

        findings.Add(new ContentFinding(ContentSeverity.Error, MalformedGold, location,
            $"{WrittenText.Shown(written)} is not an amount of gold, a whole number from 0 to {int.MaxValue}"));
        return null;
    }
}

using System.Text.Json;
using EliteMud.Game;

namespace EliteMud.Application.World.Validation;

/// <summary>
/// Binds the name a weapon's content gives its damage type to the <see cref="DamageType"/>, once, when the item is
/// loaded. Anything else is an error at its field, and the weapon is a hit, so the rest of it still loads.
/// </summary>
public static class DamageTypeBinder
{
    public const string UnknownDamageType = "Unknown damage type";
    public const string MissingDamageType = "Missing damage type";

    /// <param name="location">The file, item and field</param>
    /// <param name="written">The field as the content has it; Undefined when it isn't there</param>
    public static DamageType Bind(string location, JsonElement written, ICollection<ContentFinding> findings)
    {
        if (written.ValueKind == JsonValueKind.Undefined)
        {
            findings.Add(new ContentFinding(ContentSeverity.Error, MissingDamageType, location,
                "the weapon has no damage type"));
            return DamageType.Hit;
        }

        // A number isn't a name, not even one legacy had
        if (Text(written) is not { } name)
        {
            findings.Add(new ContentFinding(ContentSeverity.Error, UnknownDamageType, location,
                $"{written.GetRawText()} is not a damage type"));
            return DamageType.Hit;
        }

        if (DamageType.Find(name) is { } type)
        {
            return type;
        }

        findings.Add(new ContentFinding(ContentSeverity.Error, UnknownDamageType, location,
            $"'{name}' is not a damage type{ClosestName.Suggestion(name, DamageType.All.Select(known => known.Name))}"));
        return DamageType.Hit;
    }

    private static string? Text(JsonElement written)
    {
        try
        {
            return written.ValueKind == JsonValueKind.String ? written.GetString() : null;
        }
        catch (InvalidOperationException) // not valid Unicode, such as "\uD800"
        {
            return null;
        }
    }
}

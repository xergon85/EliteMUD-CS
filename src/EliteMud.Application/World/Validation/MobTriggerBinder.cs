using System.Text.Json;
using EliteMud.Game;

namespace EliteMud.Application.World.Validation;

/// <summary>
/// Reads a mob's triggers: { "kick": 5, "bash": 12 }, a skill's name and how many of 100 rolls succeed, in the order they
/// are written. The number replaces the chance the skill's own file may have. Each mistake is an error at its trigger, and
/// only that one is left out. A skill the game can't use as an attack yet is no mistake.
/// </summary>
public static class MobTriggerBinder
{
    public const string UnknownTrigger = "Unknown mob trigger";
    public const string MalformedTrigger = "Malformed mob trigger";

    /// <param name="location">The file, the mob and the field, such as "..., mob 3098 (a troll), Triggers"</param>
    public static IReadOnlyList<Trigger> Bind(
        string location, JsonElement written, SkillNames names, ICollection<ContentFinding> findings)
    {
        if (written.ValueKind != JsonValueKind.Object)
        {
            findings.Add(new ContentFinding(ContentSeverity.Error, MalformedTrigger, location,
                $"{WrittenText.Kind(written)} is not an object of skills and chances, such as {{ \"bash\": 12 }}"));
            return [];
        }

        var triggers = new List<Trigger>();
        if (!names.AreThere)
        {
            return triggers;
        }

        foreach (var field in written.EnumerateObject())
        {
            if (WrittenText.NameOf(field) is not { } name)
            {
                findings.Add(new ContentFinding(ContentSeverity.Error, UnknownTrigger, location,
                    "a skill's name isn't valid Unicode, such as a lone \\uD800"));
            }
            else if (!names.TryFind(name, out var id))
            {
                findings.Add(new ContentFinding(ContentSeverity.Error, UnknownTrigger, $"{location}.{name}",
                    $"'{name}' is not a skill{names.Suggestion(name)}"));
            }
            else if (Chance(field.Value) is not { } chance)
            {
                findings.Add(new ContentFinding(ContentSeverity.Error, MalformedTrigger, $"{location}.{name}",
                    $"{WrittenText.Shown(field.Value)} is not a chance from 0 to 100"));
            }
            else if (id is { } skill)
            {
                triggers.Add(new Trigger(skill, chance));
            }
        }

        return triggers;
    }

    /// <summary>Nothing is converted: a chance in quotes is a mistake.</summary>
    private static int? Chance(JsonElement written) =>
        written.ValueKind == JsonValueKind.Number && written.TryGetInt32(out var chance) && chance is >= 0 and <= 100
            ? chance
            : null;
}

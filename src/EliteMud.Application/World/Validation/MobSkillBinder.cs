using System.Text.Json;
using EliteMud.Game;

namespace EliteMud.Application.World.Validation;

/// <summary>
/// Reads the skills of a mob class and a mob's own, which look the same: { "dual-wield": 90, "dodge": "Level2" }. Each
/// mistake is an error at its skill, and only that skill is left out.
/// </summary>
public static class MobSkillBinder
{
    public const string UnknownSkill = "Unknown mob skill";
    public const string MalformedSkill = "Malformed mob skill";

    /// <param name="location">The file, the mob or class and the field, such as "..., mob 3098 (a troll), Skills"</param>
    public static IReadOnlyList<MobSkill> Bind(
        string location, JsonElement written, SkillNames names, ICollection<ContentFinding> findings)
    {
        if (written.ValueKind != JsonValueKind.Object)
        {
            findings.Add(new ContentFinding(ContentSeverity.Error, MalformedSkill, location,
                $"{Kind(written)} is not an object of skills and percents, such as {{ \"dodge\": 40 }}"));
            return [];
        }

        var skills = new List<MobSkill>();
        if (!names.AreThere)
        {
            return skills;
        }

        foreach (var field in written.EnumerateObject())
        {
            if (NameOf(field) is not { } name)
            {
                findings.Add(new ContentFinding(ContentSeverity.Error, UnknownSkill, location,
                    "a skill's name isn't valid Unicode, such as a lone \\uD800"));
            }
            else if (!names.TryFind(name, out var id))
            {
                findings.Add(new ContentFinding(ContentSeverity.Error, UnknownSkill, $"{location}.{name}",
                    $"'{name}' is not a skill{names.Suggestion(name)}"));
            }
            else if (Percent(field.Value) is not var (percent, timesLevel))
            {
                findings.Add(new ContentFinding(ContentSeverity.Error, MalformedSkill, $"{location}.{name}",
                    $"{WrittenText.Shown(field.Value)} is not a percent from 0 to 100, nor Level, Level2 or Level3"));
            }
            else if (id is { } skill)
            {
                skills.Add(new MobSkill(skill, percent, timesLevel));
            }
        }

        return skills;
    }

    /// <summary>Nothing is converted: a percent in quotes is a mistake.</summary>
    private static (int Percent, int TimesLevel)? Percent(JsonElement written) => written.ValueKind switch
    {
        JsonValueKind.Number when written.TryGetInt32(out var percent) && percent is >= 0 and <= 100 => (percent, 0),
        JsonValueKind.String => WrittenText.Of(written) switch
        {
            "Level" => (0, 1),
            "Level2" => (0, 2),
            "Level3" => (0, 3),
            _ => null
        },
        _ => null
    };

    private static string? NameOf(JsonProperty field)
    {
        try
        {
            return field.Name;
        }
        catch (InvalidOperationException) // not valid Unicode
        {
            return null;
        }
    }

    /// <summary>A list can be long, so it isn't shown.</summary>
    private static string Kind(JsonElement written) =>
        written.ValueKind == JsonValueKind.Array ? "a list" : WrittenText.Shown(written);
}

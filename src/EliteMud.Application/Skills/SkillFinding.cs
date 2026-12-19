using EliteMud.Application.World.Validation;

namespace EliteMud.Application.Skills;

/// <summary>One skill content finding, with the path where a builder can fix it.</summary>
public sealed record SkillFinding(
    ContentSeverity Severity, string Category, string? File, string Path, int? Id, string? Name, string Message)
{
    public const string MalformedFile = "Malformed skill file";
    public const string OldSkillFile = "Old skill file";
    public const string MalformedSkill = "Malformed skill";
    public const string DuplicateId = "Duplicate skill id";
    public const string DuplicateSlug = "Duplicate skill slug";
    public const string LeftOut = "Skill left out";

    public string Location => string.Join(", ", new[] { File, Path }.Where(part => !string.IsNullOrEmpty(part)))
                              + (Id is { } id ? $" (skill {id}{(Name is null ? "" : $" '{Name}'")})"
                                  : Name is null ? "" : $" ('{Name}')");

    public string Detail => OneLine($"{Location}: {Message}");

    public ContentFinding ToContentFinding() => new(Severity, Category, OneLine(Location), OneLine(Message));

    private static string OneLine(string text) =>
        text.Replace("\t", "\\t").Replace("\r", "\\r").Replace("\n", "\\n");
}

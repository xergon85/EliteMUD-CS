using System.Text.Json;
using EliteMud.Application.World.Validation;
using EliteMud.Game;

namespace EliteMud.Server;

/// <summary>What the content says that mobs can know: the skills' names and the mob classes, for both loaders.</summary>
/// <param name="Findings">What reading the mob classes found</param>
internal sealed record MobSkillContent(
    SkillNames Names, MobClasses Classes, IReadOnlyList<ContentFinding> Findings);

/// <summary>What a mob knows: the skills of its class (content/mob-classes), and its own before them.</summary>
internal static partial class ContentLoader
{
    internal const string BrokenMobClass = "Broken mob class";

    private const string MobClassFolder = "mob-classes";

    /// <summary>
    /// The skills' names and the mob classes of that content. Startup and --validate report the findings; a loader that
    /// falls back to its content folder doesn't, as for <see cref="MobsByLevel"/>.
    /// </summary>
    public static MobSkillContent MobSkills(string contentRoot)
    {
        var file = ReadSkills(contentRoot);
        var leftOut = file.Claims
            .Where(claim => !string.IsNullOrWhiteSpace(claim.Slug))
            .GroupBy(claim => claim.Slug!, StringComparer.Ordinal)
            .Select(claims => KeyValuePair.Create(claims.Key, OnlyId(claims)));
        var names = new SkillNames(file.Catalog, leftOut);

        var findings = new List<ContentFinding>();
        var classes = new List<MobClass>();
        var found = ContentDiscovery.Find(contentRoot, MobClassFolder);
        findings.AddRange(found.Failures.Select(failure =>
            new ContentFinding(ContentSeverity.Error, BrokenMobClass, failure.Path, failure.Reason)));
        foreach (var sameClass in found.Files.GroupBy(file => MobClasses.Key(IdOf(file.Path))))
        {
            // Nothing says which of them a mob means, so it gets none of them
            if (sameClass.Count() > 1)
            {
                findings.AddRange(sameClass.Select(file => new ContentFinding(
                    ContentSeverity.Error, BrokenMobClass, file.Path,
                    $"is the same class as {string.Join(" and ", sameClass.Where(other => other != file).Select(other => other.Path))}; " +
                    "upper and lower case and hyphens don't matter, so all of them are left out")));
            }
            else if (ReadMobClass(sameClass.Single(), names, findings) is { } mobClass)
            {
                classes.Add(mobClass);
            }
        }

        // One that is there but can't be read has its own finding
        var written = found.Files.Select(file => file.Path).Concat(found.Failures.Select(failure => failure.Path))
            .Select(IdOf).ToList();
        foreach (var missing in MobClass.Required.ExceptBy(written.Select(MobClasses.Key), MobClasses.Key))
        {
            findings.Add(new ContentFinding(ContentSeverity.Error, BrokenMobClass, $"{MobClassFolder}/{missing}.json",
                "isn't there, and mobs have the class"));
        }

        return new MobSkillContent(names, new MobClasses(classes, MobClass.Required.Concat(written)), findings);

        static string IdOf(string path) => Path.GetFileNameWithoutExtension(path);

        // Files that share a slug but not a number don't say which skill it is
        static SkillId? OnlyId(IEnumerable<AbilityFileIdentity> claims) =>
            claims.Select(claim => claim.Id).Distinct().ToArray() is [{ } id] ? new SkillId(id) : null;
    }

    /// <summary>One class. A skill with a mistake is left out; with any other mistake the class is.</summary>
    private static MobClass? ReadMobClass(ContentFile file, SkillNames names, List<ContentFinding> findings)
    {
        var source = file.Path;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file.FullPath));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Broken("", "takes an object, one mob class");
            }

            var version = Field(root, "version");
            if (version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number) || number != 1)
            {
                return Broken(", version", $"is {Shown(version)}; it takes 1");
            }

            var fileName = Path.GetFileNameWithoutExtension(file.Path);
            var id = Field(root, "id");
            if (id.ValueKind != JsonValueKind.String || id.GetString() != fileName)
            {
                return Broken(", id", $"is {Shown(id)}; it takes the file's name, \"{fileName}\"");
            }

            var name = Field(root, "name");
            if (name.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(name.GetString()))
            {
                return Broken(", name", $"is {Shown(name)}; it takes a name to show");
            }

            var skills = MobSkillBinder.Bind(
                $"{source}, class {fileName} ({name.GetString()}), skills", Field(root, "skills"), names, findings);
            return new MobClass(fileName, name.GetString()!, skills);
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException
                                          or InvalidOperationException) // the last for text that isn't valid Unicode
        {
            return Broken("", $"can't be read: {error.Message}");
        }

        MobClass? Broken(string at, string why)
        {
            findings.Add(new ContentFinding(ContentSeverity.Error, BrokenMobClass, source + at, why));
            return null;
        }

        static string Shown(JsonElement written) =>
            written.ValueKind == JsonValueKind.Undefined ? "nothing" : written.GetRawText();
    }

    /// <summary>What a mob knows at its level, with its class's skills for those its file doesn't write.</summary>
    private static IReadOnlyList<KnownAbility> ReadKnown(
        MobContent mob, string source, MobSkillContent content, List<ContentFinding> findings)
    {
        var location = $"{source}, mob {mob.Id} ({mob.ShortDescription})";
        IReadOnlyList<MobSkill> own = [];
        if (mob.Skills.ValueKind != JsonValueKind.Undefined)
        {
            own = MobSkillBinder.Bind($"{location}, Skills", mob.Skills, content.Names, findings);
        }

        return MobClass.KnownBy(content.Classes.Find($"{location}, Class", mob.Class, findings), own, mob.Level);
    }
}

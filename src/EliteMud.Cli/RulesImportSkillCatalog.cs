using System.Text.Json;
using EliteMud.Game;
using EliteMud.IO;
using EliteMud.Legacy.Import;

namespace EliteMud.Cli;

/// <summary>Reads the canonical skill identities needed by rules export, independently of server mechanics.</summary>
internal static class RulesImportSkillCatalog
{
    public static AbilityCatalog<SkillId> Read(string contentRoot)
    {
        var skills = new DirectoryInfo(Path.Combine(RulesImportPath.Normalize(contentRoot), "rules", "skills"));
        if (!RulesImportPath.InspectDirectory(skills.FullName))
            throw new DirectoryNotFoundException($"Skill catalog '{skills.FullName}' does not exist");

        var entries = new List<AbilityIdentity<SkillId>>();
        var ids = new Dictionary<SkillId, string>();
        var slugs = new Dictionary<string, string>(StringComparer.Ordinal);
        var pending = new Stack<DirectoryInfo>();
        pending.Push(skills);
        while (pending.TryPop(out var folder))
        {
            foreach (var item in folder.EnumerateFileSystemInfos().OrderBy(item => item.Name, StringComparer.Ordinal))
            {
                if (item.Name.StartsWith('.') || item is not DirectoryInfo && !item.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (item.LinkTarget is not null)
                    throw new InvalidDataException($"Skill catalog entry '{item.FullName}' is a link");
                if (item is DirectoryInfo subdirectory)
                {
                    pending.Push(subdirectory);
                    continue;
                }

                if (RegularFile.Problem(item.FullName) is { } problem)
                    throw new InvalidDataException($"Skill catalog entry '{item.FullName}' {problem}");

                var identity = ReadIdentity(item.FullName);
                if (!ids.TryAdd(identity.Id, item.FullName))
                    throw new InvalidDataException($"Ambiguous skill ID {identity.Id.Value}: '{ids[identity.Id]}' and '{item.FullName}'");
                if (!slugs.TryAdd(identity.Slug, item.FullName))
                    throw new InvalidDataException($"Ambiguous skill slug '{identity.Slug}': '{slugs[identity.Slug]}' and '{item.FullName}'");
                entries.Add(identity);
            }
        }
        if (entries.Count == 0)
            throw new InvalidDataException($"Skill catalog '{skills.FullName}' has no skill definitions");
        return new AbilityCatalog<SkillId>(entries);
    }

    private static AbilityIdentity<SkillId> ReadIdentity(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException($"{path}: a skill file must be a JSON object");

        var identity = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in root.EnumerateObject())
        {
            if (!identity.TryAdd(field.Name, field.Value))
                throw new InvalidDataException($"{path}: duplicate skill field '{field.Name}'");
        }
        if (!IsInteger("version", out var version) || version != 1)
            throw new InvalidDataException($"{path}: a skill file needs integer version 1");
        if (!IsInteger("id", out var number) || number < 1)
            throw new InvalidDataException($"{path}: a skill needs a positive integer ID");
        var slug = Text("slug");
        var name = Text("name");
        var status = Text("status") switch
        {
            "active" => AbilityStatus.Active,
            "planned" => AbilityStatus.Planned,
            "disabled" => AbilityStatus.Disabled,
            _ => throw new InvalidDataException($"{path}: skill status must be active, planned or disabled")
        };
        return new AbilityIdentity<SkillId>(new SkillId(number), slug, name, status);

        bool IsInteger(string key, out int number)
        {
            number = 0;
            return identity.TryGetValue(key, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out number);
        }

        string Text(string key) => identity.TryGetValue(key, out var value) && value.ValueKind == JsonValueKind.String &&
            value.GetString() is { } text && !string.IsNullOrWhiteSpace(text)
                ? text
                : throw new InvalidDataException($"{path}: a skill needs nonblank {key}");
    }
}

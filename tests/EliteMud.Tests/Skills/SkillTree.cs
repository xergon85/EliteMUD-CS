using System.Text.Json.Nodes;
using EliteMud.Server;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Skills;

/// <summary>One skill per file under rules/skills, as a builder moves and edits them.</summary>
internal sealed class SkillTree
{
    public const string Root = "rules/skills";

    private readonly SortedDictionary<string, JsonObject> _skills = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, string> _texts = new(StringComparer.Ordinal);

    public static SkillTree Shipped(string? contentRoot = null)
    {
        var root = contentRoot ?? Path.Combine(RealWorld.RepositoryRoot, "content");
        var tree = new SkillTree();
        foreach (var file in ContentDiscovery.Find(root, Root).Files)
        {
            tree._skills[file.Path[(Root.Length + 1)..]] = JsonNode.Parse(File.ReadAllText(file.FullPath))!.AsObject();
        }

        return tree._skills.Count > 0 ? tree : throw new InvalidOperationException($"No skill files in {root}");
    }

    public IReadOnlyDictionary<string, JsonObject> Skills => _skills;

    public JsonObject Skill(int id) => _skills.Values.Single(skill => IdOf(skill) == id);

    public string FileOf(int id) => $"{Root}/{_skills.Single(skill => IdOf(skill.Value) == id).Key}";

    public JsonObject Add(string path, JsonObject skill)
    {
        _skills[path] = skill;
        _texts.Remove(path);
        return skill;
    }

    public void Text(string path, string text)
    {
        _skills.Remove(path);
        _texts[path] = text;
    }

    public void Rewrite(int id, Func<string, string> change)
    {
        var path = _skills.Single(skill => IdOf(skill.Value) == id).Key;
        Text(path, change(_skills[path].ToJsonString()));
    }

    public JsonObject Copy(int id, string path, int copyId, string name)
    {
        var copy = Skill(id).DeepClone().AsObject();
        copy["id"] = copyId;
        copy["name"] = name;
        copy["slug"] = "fixture-" + path.Replace("/", "-").Replace(".json", "");
        return Add(path, copy);
    }

    public JsonObject Remove(int id)
    {
        var (path, skill) = _skills.Single(skill => IdOf(skill.Value) == id);
        _skills.Remove(path);
        return skill;
    }

    public void Remove(string path)
    {
        _skills.Remove(path);
        _texts.Remove(path);
    }

    public void Move(int id, string path) => Add(path, Remove(id));

    public string WriteTo(string contentRoot)
    {
        foreach (var (path, text) in _skills.Select(skill => (skill.Key, skill.Value.ToJsonString())).Concat(
                     _texts.Select(text => (text.Key, text.Value))))
        {
            var file = Path.Combine(contentRoot, Root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }

        CopyAffects(contentRoot);
        return contentRoot;
    }

    /// <summary>The shipped affects, which skills name, unless the content has some already.</summary>
    private static void CopyAffects(string contentRoot)
    {
        const string affects = "rules/affects";
        if (Directory.Exists(Path.Combine(contentRoot, affects)))
        {
            return;
        }

        foreach (var file in ContentDiscovery.Find(Path.Combine(RealWorld.RepositoryRoot, "content"), affects).Files)
        {
            var copy = Path.Combine(contentRoot, file.Path);
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file.FullPath, copy);
        }
    }

    private static int? IdOf(JsonObject skill) =>
        skill["id"] is JsonValue id && id.TryGetValue<int>(out var number) ? number : null;
}

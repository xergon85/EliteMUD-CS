using System.Text.Json.Nodes;
using EliteMud.Server;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Spells;

/// <summary>
/// The spell files of a content folder, one spell each under rules/spells, to change and write to a copy: the content's
/// own (<see cref="Shipped"/>), or any a test adds, moves or writes as text.
/// </summary>
internal sealed class SpellTree
{
    /// <summary>Where spells are, from the content folder.</summary>
    public const string Root = "rules/spells";

    private readonly SortedDictionary<string, JsonObject> _spells = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, string> _texts = new(StringComparer.Ordinal);

    /// <summary>The content's spell files, as the game finds them, each by its path under rules/spells. Never none.</summary>
    /// <param name="contentRoot">The content folder: the repository's if not given</param>
    /// <exception cref="InvalidOperationException">If the content has no spell file, so no test can pass on none</exception>
    public static SpellTree Shipped(string? contentRoot = null)
    {
        var root = contentRoot ?? Path.Combine(RealWorld.RepositoryRoot, "content");
        var tree = new SpellTree();
        foreach (var file in ContentDiscovery.Find(root, Root).Files)
        {
            tree._spells[file.Path[(Root.Length + 1)..]] = JsonNode.Parse(File.ReadAllText(file.FullPath))!.AsObject();
        }

        return tree._spells.Count > 0 ? tree : throw new InvalidOperationException($"No spell files in {root}");
    }

    /// <summary>Every spell written as an object, by path.</summary>
    public IReadOnlyDictionary<string, JsonObject> Spells => _spells;

    /// <summary>The spell with that id.</summary>
    public JsonObject Spell(int id) => _spells.Values.Single(spell => IdOf(spell) == id);

    /// <summary>Where the spell with that id is, from the content folder: "rules/spells/bless.json".</summary>
    public string FileOf(int id) => $"{Root}/{_spells.Single(spell => IdOf(spell.Value) == id).Key}";

    /// <summary>A spell file at that path under rules/spells, such as "wards/favor.json".</summary>
    public JsonObject Add(string path, JsonObject spell)
    {
        _spells[path] = spell;
        return spell;
    }

    /// <summary>A file at that path under rules/spells written exactly as given, which a JSON object couldn't hold.</summary>
    public void Text(string path, string text)
    {
        _spells.Remove(path);
        _texts[path] = text;
    }

    /// <summary>The spell with that id written as text, changed by <paramref name="change"/>.</summary>
    public void Rewrite(int id, Func<string, string> change)
    {
        var path = _spells.Single(spell => IdOf(spell.Value) == id).Key;
        Text(path, change(_spells[path].ToJsonString()));
    }

    /// <summary>A copy of a spell at another path, id and name.</summary>
    public JsonObject Copy(int id, string path, int copyId, string name)
    {
        var copy = Spell(id).DeepClone().AsObject();
        copy["id"] = copyId;
        copy["name"] = name;
        copy["slug"] = "fixture-" + path.Replace("/", "-").Replace(".json", "");
        return Add(path, copy);
    }

    /// <summary>Takes the spell with that id out, returning it.</summary>
    public JsonObject Remove(int id)
    {
        var (path, spell) = _spells.Single(spell => IdOf(spell.Value) == id);
        _spells.Remove(path);
        return spell;
    }

    /// <summary>Takes the file at that path under rules/spells out.</summary>
    public void Remove(string path)
    {
        _spells.Remove(path);
        _texts.Remove(path);
    }

    /// <summary>The spell with that id at another path under rules/spells.</summary>
    public void Move(int id, string to) => Add(to, Remove(id));

    /// <summary>Writes every file under that content folder's rules/spells.</summary>
    public string WriteTo(string contentRoot)
    {
        Directory.CreateDirectory(Path.Combine(contentRoot, "rules", "spells"));
        foreach (var (path, text) in _spells.Select(spell => (spell.Key, spell.Value.ToJsonString())).Concat(
                     _texts.Select(text => (text.Key, text.Value))))
        {
            var file = Path.Combine(contentRoot, "rules", "spells", path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }

        return contentRoot;
    }

    private static int? IdOf(JsonObject spell) =>
        spell["id"] is JsonValue id && id.TryGetValue<int>(out var number) ? number : null;
}

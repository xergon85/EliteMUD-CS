using System.Text.Json.Nodes;

namespace EliteMud.Tests.Skills;

/// <summary>
/// Changes the class files of a content copy. Where the copy links to the real classes, it gets files of its own first,
/// so nothing is written through to them.
/// </summary>
internal static class ClassFiles
{
    private const string Here = "\"__here\"";

    public static void Edit(string contentRoot, string classId, Action<JsonObject> change)
    {
        var path = Path.Combine(Own(contentRoot), $"{classId}.json");
        var json = Read(path);
        change(json);
        File.WriteAllText(path, json.ToJsonString());
    }

    /// <summary>Gives a class that training, written exactly as given, which a JSON object couldn't hold.</summary>
    public static void Train(string contentRoot, string classId, string training)
    {
        Edit(contentRoot, classId, json => json["training"] = "__here");
        var path = Path.Combine(contentRoot, "classes", $"{classId}.json");
        File.WriteAllText(path, File.ReadAllText(path).Replace(Here, training, StringComparison.Ordinal));
    }

    /// <summary>Takes a skill or spell out of what every class teaches, for a copy without its file.</summary>
    public static void Forget(string contentRoot, string slug)
    {
        foreach (var path in Directory.GetFiles(Own(contentRoot), "*.json"))
        {
            var json = Read(path);
            foreach (var (list, field) in new[] { ("skills", "skill"), ("spells", "spell") })
            {
                var rows = json["training"]![list]!.AsArray();
                foreach (var row in rows.Where(row => (string?)row![field] == slug).ToList())
                {
                    rows.Remove(row);
                }
            }

            File.WriteAllText(path, json.ToJsonString());
        }
    }

    private static JsonObject Read(string path) => JsonNode.Parse(File.ReadAllText(path))!.AsObject();

    /// <summary>The copy's own folder of class files.</summary>
    private static string Own(string contentRoot)
    {
        var classes = Path.Combine(contentRoot, "classes");
        if (new DirectoryInfo(classes).LinkTarget is { } real)
        {
            Directory.Delete(classes); // the link only
            Directory.CreateDirectory(classes);
            foreach (var file in Directory.GetFiles(real, "*.json"))
            {
                File.Copy(file, Path.Combine(classes, Path.GetFileName(file)));
            }
        }

        return classes;
    }
}

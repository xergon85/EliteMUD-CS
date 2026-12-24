using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using EliteMud.Application.Affects;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Session;

/// <summary>
/// A character's Affects field: an object, version 2, with one entry per affect: its source, the hours left (0 is the
/// last hour), the level it was given at and what gave it. Its bonuses and messages are not saved: they come from the
/// source's definition when it is loaded. What the game can't use at login is dropped, with a warning that has what was
/// saved, and nothing of it is remembered, so the next save no longer has it.
/// </summary>
/// <example>
/// <c>{"Version":2,"Affects":[{"Source":{"Kind":"spell","Id":3},"Hours":5,"Level":10,"Origin":{"Kind":"cast","Id":3}}]}</c>
/// </example>
internal static class SavedAffects
{
    private const int Version = 2;

    private const string Field = "Affects";

    /// <summary>Far deeper than any save, so that a damaged entry is dropped alone and doesn't cost the others.</summary>
    private const int MaxDepth = 1000;

    private static readonly JsonWriterOptions Writing = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The affects the field holds that the game can use, in the order they were saved.</summary>
    public static List<Affect> Load(string? json, AffectDefinitions definitions, Action<string> warn)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        JsonElement root;
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = MaxDepth });
            root = document.RootElement.Clone();
        }
        catch (JsonException error)
        {
            warn($"{Field} can't be read ({error.Message}); loaded as none; it held: {json}");
            return [];
        }

        if (root.ValueKind == JsonValueKind.Null)
        {
            return [];
        }

        if (Entries(root) is not { } entries)
        {
            warn($"{Field} is not saved affects of this version; loaded as none; it held: {json}");
            return [];
        }

        var affects = new List<Affect>();
        var index = 0;
        foreach (var entry in entries.EnumerateArray())
        {
            var problem = Problem(entry, out var source, out var hours, out var invocationLevel, out var origin);
            if (problem is null && hours >= 0)
            {
                problem = affects.Any(affect => affect.Source == source)
                    ? "is on already"
                    : Restore(definitions.Find(source), hours, invocationLevel, origin, affects);
            }

            if (problem != null)
            {
                var name = source == default ? "" : $" ({definitions.Describe(source)})";
                warn($"{Field}[{index}]{name} {problem}; dropped; it held: {entry.GetRawText()}");
            }

            index++;
        }

        // The version before this one also saved what it couldn't use
        foreach (var other in root.EnumerateObject().Where(other => other.Name is not (nameof(Version) or Field)))
        {
            warn($"{Field} also has \"{other.Name}\", which the game doesn't use; dropped; it held: {other.Value.GetRawText()}");
        }

        return affects;
    }

    /// <summary>The field to save: null when there is nothing.</summary>
    public static string? Save(IReadOnlyList<Affect> affects)
    {
        if (affects.Count == 0)
        {
            return null;
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, Writing))
        {
            writer.WriteStartObject();
            writer.WriteNumber(nameof(Version), Version);
            writer.WriteStartArray(Field);
            foreach (var affect in affects)
            {
                WriteEntry(writer, affect);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteEntry(Utf8JsonWriter writer, Affect affect)
    {
        writer.WriteStartObject();
        writer.WritePropertyName("Source");
        WriteId(writer, affect.Source.Kind, affect.Source.Id);
        writer.WriteNumber("Hours", affect.DurationHours);
        writer.WriteNumber("Level", affect.InvocationLevel);
        if (affect.Origin is { } origin)
        {
            writer.WritePropertyName("Origin");
            WriteId(writer, origin.Kind, origin.Id);
        }

        writer.WriteEndObject();
    }

    private static void WriteId(Utf8JsonWriter writer, string kind, int id)
    {
        writer.WriteStartObject();
        writer.WriteString("Kind", kind);
        writer.WriteNumber("Id", id);
        writer.WriteEndObject();
    }

    /// <summary>
    /// The list of affects in a save of this version; null if it isn't one. A name that is there twice makes it none: a
    /// reader sees only the last, so the others would be lost without a word.
    /// </summary>
    private static JsonElement? Entries(JsonElement root)
    {
        try
        {
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var names = root.EnumerateObject().Select(property => property.Name).ToList();
            return names.Distinct().Count() == names.Count
                   && root.TryGetProperty(nameof(Version), out var version) && version.ValueKind == JsonValueKind.Number
                   && version.TryGetInt32(out var number) && number == Version
                   && root.TryGetProperty(Field, out var list) && list.ValueKind == JsonValueKind.Array
                ? list
                : null;
        }
        catch (InvalidOperationException)
        {
            return null; // a name that can't be decoded
        }
    }

    /// <summary>Adds the affect its definition rebuilds, or says why the game can't use it now.</summary>
    private static string? Restore(
        IAffectDefinition? definition, int hours, int invocationLevel, AffectOrigin? origin, List<Affect> affects)
    {
        if (definition is null)
        {
            return "is an affect the game can't use now";
        }

        try
        {
            affects.Add(definition.Restore(hours, invocationLevel, origin));
            return null;
        }
        catch (FormulaEvaluationException error)
        {
            return $"can't be worked out now ({error.Message})";
        }
    }

    /// <summary>
    /// What is wrong with an entry, if anything. One below 0 hours has worn off, whatever else it holds: it is read no
    /// further.
    /// </summary>
    /// <param name="source">What it is an affect of; the default when that can't be read</param>
    private static string? Problem(
        JsonElement entry, out AffectSource source, out int hours, out int invocationLevel, out AffectOrigin? origin)
    {
        (source, hours, invocationLevel, origin) = (default, 0, 0, null);
        if (entry.ValueKind != JsonValueKind.Object)
        {
            return "is not an affect";
        }

        try
        {
            if (!entry.TryGetProperty("Source", out var sourceField))
            {
                return "has no \"Source\"";
            }

            if (Id(sourceField) is not var (kind, id))
            {
                return $"has \"Source\" {sourceField.GetRawText()}, not a kind and an id";
            }

            source = new AffectSource(kind, id);
            if (WholeNumber(entry, "Hours", out hours) is { } hoursProblem)
            {
                return hoursProblem;
            }

            if (hours < 0)
            {
                return null;
            }

            if (WholeNumber(entry, "Level", out invocationLevel) is { } levelProblem)
            {
                return levelProblem;
            }

            if (entry.TryGetProperty("Origin", out var originField) && originField.ValueKind != JsonValueKind.Null)
            {
                if (Id(originField) is not var (originKind, originId))
                {
                    return $"has \"Origin\" {originField.GetRawText()}, not a kind and an id";
                }

                origin = new AffectOrigin(originKind, originId);
            }

            return null;
        }
        catch (InvalidOperationException)
        {
            return "has a name that can't be decoded";
        }
    }

    private static (string Kind, int Id)? Id(JsonElement field) =>
        field.ValueKind == JsonValueKind.Object
        && field.TryGetProperty("Kind", out var kind) && Text(kind) is { } text
        && field.TryGetProperty("Id", out var id) && id.ValueKind == JsonValueKind.Number && id.TryGetInt32(out var number)
            ? (text, number)
            : null;

    /// <summary>A string's text; null if it isn't one, or can't be decoded (an escaped half of a surrogate pair).</summary>
    private static string? Text(JsonElement field)
    {
        if (field.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        try
        {
            return field.GetString();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static string? WholeNumber(JsonElement entry, string name, out int value)
    {
        value = 0;
        if (!entry.TryGetProperty(name, out var field))
        {
            return $"has no \"{name}\"";
        }

        return field.ValueKind == JsonValueKind.Number && field.TryGetInt32(out value)
            ? null
            : $"has \"{name}\" {field.GetRawText()}, not a whole number";
    }
}

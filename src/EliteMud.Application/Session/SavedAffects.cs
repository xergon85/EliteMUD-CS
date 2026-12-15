using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using EliteMud.Application.Affects;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Session;

/// <summary>
/// A character's Affects field. Saves write an object, version 2: one entry per affect with its source, the hours left
/// (0 is the last hour), the level it was given at and what gave it. Its bonuses and messages are not saved: they come
/// from the source's definition when it is loaded. An old save is a list of rows (<see cref="OldAffectRows"/>).
/// Whatever can't be used now is kept as it was, apart from the live affects, and written back once by each save.
/// </summary>
/// <example>
/// <c>{"Version":2,"Affects":[{"Source":{"Kind":"spell","Id":3},"Hours":5,"Level":10,"Origin":{"Kind":"cast","Id":3}}]}</c>
/// </example>
internal static class SavedAffects
{
    private const int Version = 2;

    /// <summary>How deep an old list can be: System.Text.Json's default.</summary>
    private const int MaxListDepth = 64;

    private static readonly JsonWriterOptions Writing = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The affects the field restores, and what it holds that can't be used now.</summary>
    public static (List<Affect> Affects, KeptAffects? Kept) Load(
        string? json, AffectDefinitions definitions, Action<string> warn)
    {
        const string field = "Affects";
        if (string.IsNullOrWhiteSpace(json))
        {
            return ([], null);
        }

        JsonElement root;
        try
        {
            // An old list's rows are kept one level deeper, in OldAffects, and retired ones one more, in Retired, so a
            // save may be two levels deeper than a list can be
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = MaxListDepth + 2 });
            root = document.RootElement.Clone();
            if (root.ValueKind == JsonValueKind.Array)
            {
                using var _ = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = MaxListDepth });
            }
        }
        catch (JsonException error)
        {
            return Unreadable(json, $"can't be read ({error.Message})", warn);
        }

        if (root.ValueKind == JsonValueKind.Null)
        {
            return ([], null);
        }

        if (root.ValueKind == JsonValueKind.Array)
        {
            var (old, keptRows) = OldAffectRows.Read([.. root.EnumerateArray()], field, definitions, warn);
            return (old, Kept(old, new KeptAffects([], keptRows, null), warn));
        }

        var unreadable = default(JsonElement);
        if (root.ValueKind != JsonValueKind.Object || HasRepeatedNames(root)
            || !root.TryGetProperty(nameof(Version), out var version) || version.ValueKind != JsonValueKind.Number
            || !version.TryGetInt32(out var number) || number != Version
            || !root.TryGetProperty(field, out var list) || list.ValueKind != JsonValueKind.Array
            || List(root, field) is not { } entries || List(root, "OldAffects") is not { } oldEntries
            || entries.Concat(oldEntries).Any(entry => Depth(entry) > MaxListDepth - 1)
            || Retired(root) is not var (retiredEntries, retiredOldEntries)
            || root.TryGetProperty("Unreadable", out unreadable)
            && (unreadable.ValueKind is not (JsonValueKind.Null or JsonValueKind.String)
                || unreadable.ValueKind == JsonValueKind.String && Text(unreadable) is null))
        {
            return Unreadable(json, "is neither a list of affects nor saved affects of this version", warn);
        }

        var affects = new List<Affect>();
        var kept = new List<KeptAffect>();
        for (var index = 0; index < entries.Count; index++)
        {
            var entry = entries[index];
            var name = $"{field}[{index}]";
            if (Problem(entry, out var source, out var hours, out var level, out var origin, out var amounts) is
                { } problem)
            {
                warn($"{name} {problem}; kept as it was, granting nothing");
                kept.Add(new KeptAffect(entry.GetRawText(), source == default ? null : source));
            }
            else if (hours < 0)
            {
                // Worn off
            }
            else if (definitions.Find(source) is not { } definition)
            {
                warn($"{name} ({source}) is an affect the game doesn't have now; kept as it was, granting nothing, " +
                     $"with its {hours} hours");
                kept.Add(new KeptAffect(entry.GetRawText(), source));
            }
            else if (Restore(definition, hours, level, origin, amounts) is (var failure, var affect) && failure != null)
            {
                warn($"{name} ({source}) {failure}; kept as it was, granting nothing");
                kept.Add(new KeptAffect(entry.GetRawText(), source));
            }
            else
            {
                foreach (var saved in affect!.SavedAmounts)
                {
                    warn($"{name} ({source}) has no level for a bonus that depends on it; keeps its saved " +
                         $"{saved.Amount} until it ends or is given again");
                }

                affects.Add(affect);
            }
        }

        var (fromOld, keptOld) = OldAffectRows.Read(oldEntries, "OldAffects", definitions, warn);
        var text = unreadable.ValueKind == JsonValueKind.String ? Text(unreadable) : null;
        if (text != null)
        {
            warn($"{field} still holds what couldn't be read before, kept as it was: {text}");
        }

        // A save holds an affect's source once, but one kept and since mended can meet a later one: the later is on,
        // as a new cast replaces; live affects are saved before kept ones
        var restored = new List<Affect>();
        foreach (var affect in affects.Concat(fromOld))
        {
            if (restored.Any(other => other.Source == affect.Source))
            {
                warn($"{field} has {affect.Source} more than once; the first saved is on, the other dropped");
            }
            else
            {
                restored.Add(affect);
            }
        }

        var retired = retiredEntries.Count + retiredOldEntries.Count;
        if (retired > 0)
        {
            warn($"{field} holds {retired} retired {(retired == 1 ? "entry" : "entries")} of affects that have been " +
                 $"on since; kept as {(retired == 1 ? "it was" : "they were")}, never restored");
        }

        return (restored, Kept(restored, new KeptAffects(kept, keptOld, text)
        {
            RetiredEntries = retiredEntries, RetiredOldEntries = retiredOldEntries
        }, warn));
    }

    /// <summary>The affect its definition rebuilds from a save, or why it can't now.</summary>
    internal static (string? Failure, Affect? Affect) Restore(IAffectDefinition definition, int hours, int? level,
        AffectOrigin? origin, IReadOnlyList<IStatModifier> amounts)
    {
        try
        {
            return definition.Restore(hours, level, origin, amounts) is { } affect
                ? (null, affect)
                : ("needs a level the save doesn't have for a bonus it holds no amount of", null);
        }
        catch (FormulaEvaluationException error)
        {
            return ($"can't be worked out now ({error.Message})", null);
        }
    }

    /// <summary>The field to save: null when there is nothing.</summary>
    public static string? Save(IReadOnlyList<Affect> affects, KeptAffects? kept)
    {
        kept ??= new KeptAffects([], [], null);
        if (affects.Count == 0 && kept.IsEmpty)
        {
            return null;
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, Writing))
        {
            writer.WriteStartObject();
            writer.WriteNumber(nameof(Version), Version);
            writer.WriteStartArray("Affects");
            foreach (var affect in affects)
            {
                WriteEntry(writer, affect);
            }

            foreach (var entry in kept.Entries)
            {
                writer.WriteRawValue(entry.Raw);
            }

            writer.WriteEndArray();
            if (kept.OldEntries.Count > 0)
            {
                writer.WriteStartArray("OldAffects");
                foreach (var entry in kept.OldEntries)
                {
                    writer.WriteRawValue(entry.Raw);
                }

                writer.WriteEndArray();
            }

            if (kept.Unreadable != null)
            {
                writer.WriteString("Unreadable", kept.Unreadable);
            }

            if (kept.RetiredEntries.Count + kept.RetiredOldEntries.Count > 0)
            {
                writer.WriteStartObject("Retired");
                WriteRaw(writer, "Affects", kept.RetiredEntries);
                WriteRaw(writer, "OldAffects", kept.RetiredOldEntries);
                writer.WriteEndObject();
            }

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
        if (affect.InvocationLevel is { } level)
        {
            writer.WriteNumber("Level", level);
        }

        if (affect.Origin is { } origin)
        {
            writer.WritePropertyName("Origin");
            WriteId(writer, origin.Kind, origin.Id);
        }

        if (affect.SavedAmounts.Count > 0)
        {
            writer.WriteStartArray("Amounts");
            foreach (var saved in affect.SavedAmounts)
            {
                writer.WriteStartObject();
                writer.WriteString("Stat", StatCatalog.All.First(stat => stat.Makes(saved)).Key);
                writer.WriteNumber("Amount", saved.Amount);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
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

    private static (List<Affect>, KeptAffects?) Unreadable(string json, string why, Action<string> warn)
    {
        warn($"Affects {why}; loaded as none; it held: {json}");
        return ([], new KeptAffects([], [], json));
    }

    /// <summary>
    /// What is kept, with the entries of an affect that is on retired: whenever that affect ends, they must not bring it
    /// back. Null if nothing is kept.
    /// </summary>
    private static KeptAffects? Kept(IReadOnlyList<Affect> on, KeptAffects kept, Action<string> warn)
    {
        // The entries were warned about as they were read; this tells, once per affect, what became of them
        foreach (var source in on.Select(affect => affect.Source))
        {
            var count = kept.Entries.Concat(kept.OldEntries).Count(entry => entry.Source == source);
            if (count > 0)
            {
                warn($"Affects kept {count} {(count == 1 ? "entry" : "entries")} of {source}, which is on; retired, " +
                     "never restored");
            }

            kept = kept.Retire(source);
        }

        return kept.IsEmpty ? null : kept;
    }

    /// <summary>
    /// Whether a name is in the object twice (a reader sees only the last, so the others would be lost) or can't be
    /// decoded.
    /// </summary>
    private static bool HasRepeatedNames(JsonElement root)
    {
        try
        {
            var names = root.EnumerateObject().Select(property => property.Name).ToList();
            return names.Distinct().Count() != names.Count;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    /// <summary>The retired entries and old rows: none if there is no Retired; null if it isn't what a save writes.</summary>
    private static (List<string> Entries, List<string> OldEntries)? Retired(JsonElement root)
    {
        if (!root.TryGetProperty("Retired", out var retired) || retired.ValueKind == JsonValueKind.Null)
        {
            return ([], []);
        }

        // Only what a save writes: one or both lists, each once, and nothing else, so a misspelled or repeated list isn't
        // taken for none
        try
        {
            var names = retired.ValueKind == JsonValueKind.Object
                ? retired.EnumerateObject().Select(list => list.Value.ValueKind == JsonValueKind.Array ? list.Name : "")
                    .ToList()
                : [];
            return names.Count > 0 && names.All(name => name is "Affects" or "OldAffects")
                                   && names.Distinct().Count() == names.Count
                                   && List(retired, "Affects") is { } entries
                                   && List(retired, "OldAffects") is { } oldEntries
                ? ([.. entries.Select(entry => entry.GetRawText())], [.. oldEntries.Select(entry => entry.GetRawText())])
                : null;
        }
        catch (InvalidOperationException)
        {
            return null; // a name that can't be decoded
        }
    }

    /// <summary>
    /// How deep an element's containers go: 0 for a value. An entry of Affects or OldAffects may be retired, one level deeper, so it
    /// can be no deeper than the save allows less that level.
    /// </summary>
    private static int Depth(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object =>
            1 + element.EnumerateObject().Select(property => Depth(property.Value)).DefaultIfEmpty(0).Max(),
        JsonValueKind.Array => 1 + element.EnumerateArray().Select(Depth).DefaultIfEmpty(0).Max(),
        _ => 0
    };

    private static void WriteRaw(Utf8JsonWriter writer, string name, IReadOnlyList<string> entries)
    {
        if (entries.Count == 0)
        {
            return;
        }

        writer.WriteStartArray(name);
        foreach (var entry in entries)
        {
            writer.WriteRawValue(entry);
        }

        writer.WriteEndArray();
    }

    /// <summary>The object's list of that name: empty if it has none, null if it isn't a list.</summary>
    private static List<JsonElement>? List(JsonElement root, string name) =>
        !root.TryGetProperty(name, out var list) || list.ValueKind == JsonValueKind.Null ? []
        : list.ValueKind == JsonValueKind.Array ? [.. list.EnumerateArray()]
        : null;

    private static string? Problem(JsonElement entry, out AffectSource source, out int hours, out int? level,
        out AffectOrigin? origin, out List<IStatModifier> amounts)
    {
        (source, hours, level, origin, amounts) = (default, 0, null, null, []);
        if (entry.ValueKind != JsonValueKind.Object)
        {
            return $"is {entry.GetRawText()}, not an affect";
        }

        if (!entry.TryGetProperty("Source", out var sourceField))
        {
            return "has no \"Source\"";
        }

        if (Id(sourceField) is not var (kind, id))
        {
            return $"has \"Source\" {sourceField.GetRawText()}, not a kind and an id";
        }

        source = new AffectSource(kind, id);
        if (WholeNumber(entry, "Hours", out hours, required: true) is { } hoursProblem)
        {
            return hoursProblem;
        }

        if (WholeNumber(entry, "Level", out var savedLevel, required: false) is { } levelProblem)
        {
            return levelProblem;
        }

        level = entry.TryGetProperty("Level", out var levelField) && levelField.ValueKind != JsonValueKind.Null
            ? savedLevel
            : null;
        if (entry.TryGetProperty("Origin", out var originField) && originField.ValueKind != JsonValueKind.Null)
        {
            if (Id(originField) is not var (originKind, originId))
            {
                return $"has \"Origin\" {originField.GetRawText()}, not a kind and an id";
            }

            origin = new AffectOrigin(originKind, originId);
        }

        if (List(entry, "Amounts") is not { } savedAmounts)
        {
            return $"has \"Amounts\" {entry.GetProperty("Amounts").GetRawText()}, not a list";
        }

        foreach (var saved in savedAmounts)
        {
            if (saved.ValueKind != JsonValueKind.Object
                || !saved.TryGetProperty("Stat", out var stat) || Text(stat) is not { } key
                || StatCatalog.Find(key)?.Modifier(0) is null
                || WholeNumber(saved, "Amount", out var amount, required: true) is not null)
            {
                return $"has \"Amounts\" entry {saved.GetRawText()}, not a stat and an amount";
            }

            amounts.Add(StatCatalog.Find(key)!.Modifier(amount)!);
        }

        return null;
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

    private static string? WholeNumber(JsonElement entry, string name, out int value, bool required)
    {
        value = 0;
        if (!entry.TryGetProperty(name, out var field) || !required && field.ValueKind == JsonValueKind.Null)
        {
            return required ? $"has no \"{name}\"" : null;
        }

        return field.ValueKind == JsonValueKind.Number && field.TryGetInt32(out value)
            ? null
            : $"has \"{name}\" {field.GetRawText()}, not a whole number";
    }
}

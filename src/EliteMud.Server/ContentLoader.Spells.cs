using System.Text.Json;
using EliteMud.Application.Spells;
using EliteMud.Application.World.Validation;
using EliteMud.Game;
using Microsoft.Extensions.Logging;

namespace EliteMud.Server;

/// <summary>The spells a spell file defines that can be used, every finding about it, and how many entries it left out.</summary>
internal sealed record SpellFile(
    IReadOnlyDictionary<int, SpellMetadata> Spells, IReadOnlyList<SpellFinding> Findings, int LeftOut);

/// <summary>
/// The reader of content/spells/spells.json. It checks the file's shape: the envelope and each entry on its own, each
/// field's JSON type, and fields nothing reads or written twice, in class restrictions and mechanics too. An effect is
/// kept as written, for its kind to bind (<see cref="SpellEffect"/>); the old ways to write a heal or a timed affect go
/// through their adapters. An entry with an error is left out, and so is every entry whose id another entry has.
/// </summary>
internal static partial class ContentLoader
{
    private const string SpellsFileName = "spells/spells.json";

    private static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];

    /// <summary>The spells the file defines that can be used, each finding logged.</summary>
    /// <param name="log">Where the findings go (default: the server's log)</param>
    public static IReadOnlyDictionary<int, SpellMetadata> LoadSpells(string contentRoot, ILogger? log = null)
    {
        log ??= Log;
        var file = ReadSpells(contentRoot);
        foreach (var finding in file.Findings)
        {
            log.Log(finding.Severity == ContentSeverity.Error ? LogLevel.Error : LogLevel.Warning,
                "{Finding}", finding.Detail);
        }

        log.LogInformation("Loaded {Count} spell definitions from {Path}", file.Spells.Count, SpellsFileName);
        return file.Spells;
    }

    /// <summary>The spell file read and checked, without logging: startup and --validate report the findings.</summary>
    public static SpellFile ReadSpells(string contentRoot)
    {
        var findings = new List<SpellFinding>();
        var none = new SpellFile(new Dictionary<int, SpellMetadata>(), findings, 0);
        void FileError(string at, string message) => findings.Add(new SpellFinding(
            ContentSeverity.Error, SpellFinding.MalformedFile, SpellsFileName, at, null, null, message));

        JsonDocument document;
        try
        {
            // The bytes, so UTF-8 that isn't valid is found rather than read as a replacement character
            var bytes = File.ReadAllBytes(Path.Combine(contentRoot, "spells", "spells.json"));
            document = JsonDocument.Parse(bytes.AsMemory(bytes.AsSpan().StartsWith(Utf8Bom) ? Utf8Bom.Length : 0));
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            findings.Add(new SpellFinding(ContentSeverity.Warning, SpellFinding.LeftOut, SpellsFileName, "", null, null,
                "isn't there, so the content defines no spell"));
            return none;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            FileError("", $"can't be read: {error.Message}");
            return none;
        }
        catch (JsonException error)
        {
            FileError("", $"isn't JSON at line {error.LineNumber + 1}, column {error.BytePositionInLine + 1}: " +
                          error.Message.Split(" LineNumber:")[0]);
            return none;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                FileError("", $"is {ContentProblem.Written(root)}; it takes an object with version, description and spells");
                return none;
            }

            // The envelope can't be read by name then, but its spells still can
            if (root.EnumerateObject().Select(field => BrokenText(field, "", skip: "spells"))
                    .FirstOrDefault(broken => broken != null) is { } brokenAt)
            {
                FileError(brokenAt, BrokenTextMessage);
                return ReadableField(root, "spells") is { ValueKind: JsonValueKind.Array } listed
                    ? ReadEntries(listed, findings)
                    : none;
            }

            var envelope = new JsonFields(root, "", "the spell file", FileError);
            envelope.Number("version");
            envelope.Text("description");
            var spells = envelope.Typed("spells", JsonValueKind.Array, "a list of spells", orNull: false);
            envelope.Unknown();
            if (!envelope.Has("spells"))
            {
                FileError("", "has no spells, the list of spells");
            }

            return spells is { } entries ? ReadEntries(entries, findings) : none;
        }
    }

    private static SpellFile ReadEntries(JsonElement entries, List<SpellFinding> findings)
    {
        var spells = new Dictionary<int, SpellMetadata>();
        var claims = new List<(int Id, string At, string? Name, bool Kept)>();
        var leftOut = 0;
        foreach (var (entry, index) in entries.EnumerateArray().Select((entry, index) => (entry, index)))
        {
            var at = $"spells[{index}]";
            if (entry.ValueKind != JsonValueKind.Object)
            {
                findings.Add(new SpellFinding(ContentSeverity.Error, SpellFinding.MalformedSpell, SpellsFileName, at,
                    null, null, $"is {ContentProblem.Written(entry)}; it takes an object, one spell"));
                leftOut++;
                continue;
            }

            if (entry.EnumerateObject().Select(field => BrokenText(field, at)).FirstOrDefault(broken => broken != null)
                is { } brokenAt)
            {
                // Its id still claims, as a broken entry's does
                if (ReadableField(entry, "id") is { ValueKind: JsonValueKind.Number } writtenId
                    && writtenId.TryGetInt32(out var claimed) && claimed >= 1)
                {
                    claims.Add((claimed, at, null, false));
                }

                findings.Add(new SpellFinding(ContentSeverity.Error, SpellFinding.MalformedSpell, SpellsFileName,
                    brokenAt, null, null, BrokenTextMessage));
                leftOut++;
                continue;
            }

            var errors = new List<(string At, string Message)>();
            var (spell, id, name, position) =
                ReadSpell(new JsonFields(entry, at, "a spell", (path, message) => errors.Add((path, message))));
            SpellFinding Found(ContentSeverity severity, string category, string path, string message) =>
                new(severity, category, SpellsFileName, path, id, name, message);

            findings.AddRange(errors.Select(error =>
                Found(ContentSeverity.Error, SpellFinding.MalformedSpell, error.At, error.Message)));
            var kept = errors.Count == 0 && spell.Id >= 1;
            if (id >= 1)
            {
                claims.Add((spell.Id, at, name, kept));
            }

            if (!kept)
            {
                if (errors.Count == 0)
                {
                    findings.Add(Found(ContentSeverity.Warning, SpellFinding.LeftOut, $"{at}.id",
                        $"is {spell.Id}; spells are numbered from 1. Left out."));
                }

                leftOut++;
                continue;
            }

            if (position is not null)
            {
                findings.Add(Found(ContentSeverity.Warning, SpellFinding.DefaultUsed, $"{at}.minimumPosition",
                    $"has no valid minimumPosition ('{position}'); using Standing."));
            }

            spells[spell.Id] = spell with { Source = new ContentSource(SpellsFileName, at) };
        }

        // Neither file order nor entry order picks one: a reorder would change what a saved spell does
        foreach (var claimed in claims.GroupBy(claim => claim.Id).Where(claimed => claimed.Count() > 1))
        {
            foreach (var claim in claimed)
            {
                var others = string.Join(", ", claimed.Where(other => other != claim).Select(other => other.At));
                findings.Add(new SpellFinding(ContentSeverity.Error, SpellFinding.DuplicateId, SpellsFileName,
                    $"{claim.At}.id", claim.Id, claim.Name,
                    $"is {claim.Id}, as at {others}; no spell with this id counts until only one has it"));
            }

            spells.Remove(claimed.Key);
            leftOut += claimed.Count(claim => claim.Kept);
        }

        return new SpellFile(spells, findings, leftOut);
    }

    /// <summary>
    /// The value of the one field with that name, without regard to case, in an object some of whose names may not be
    /// readable as text; null if none or more than one.
    /// </summary>
    private static JsonElement? ReadableField(JsonElement value, string name)
    {
        var fields = value.EnumerateObject().Where(field =>
        {
            try
            {
                return string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase);
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }).ToList();
        return fields is [var only] ? only.Value : null;
    }

    private const string BrokenTextMessage = "is text that isn't valid Unicode, such as a lone \\uD800";

    /// <summary>
    /// The first place in a field, its name or anything in its value, whose text isn't valid Unicode (an escaped lone
    /// surrogate, which JSON allows and reading it as text refuses); null if none.
    /// </summary>
    /// <param name="skip">A field whose value isn't checked, as the spells, whose entries are checked one by one</param>
    private static string? BrokenText(JsonProperty field, string at, string? skip = null)
    {
        string name;
        try
        {
            name = field.Name;
        }
        catch (InvalidOperationException)
        {
            return at;
        }

        return string.Equals(name, skip, StringComparison.OrdinalIgnoreCase) ? null : BrokenText(field.Value, at.Length == 0 ? name : $"{at}.{name}");
    }

    private static string? BrokenText(JsonElement value, string at)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                return value.EnumerateObject().Select(field => BrokenText(field, at)).FirstOrDefault(broken => broken != null);
            case JsonValueKind.Array:
                return value.EnumerateArray().Select((item, index) => BrokenText(item, $"{at}[{index}]"))
                    .FirstOrDefault(broken => broken != null);
            case JsonValueKind.String:
                try
                {
                    value.GetString();
                    return null;
                }
                catch (InvalidOperationException)
                {
                    return at;
                }
            default:
                return null;
        }
    }

    /// <summary>
    /// One entry as metadata, with its fields' errors told to <paramref name="spell"/>'s error sink; its id and name as
    /// written, if they can be read; and its minimumPosition as written if that isn't one the game takes, which it
    /// reads as Standing.
    /// </summary>
    private static (SpellMetadata Spell, int? Id, string? Name, string? Position) ReadSpell(JsonFields spell)
    {
        if (!spell.Has("id"))
        {
            spell.Error("", "has no id");
        }

        var written = spell.Number("id");
        var id = written ?? 0;
        var name = spell.Text("name");
        var description = spell.Text("description");
        var type = spell.Text("type");
        var school = spell.Text("school");
        var minimumLevel = spell.Number("minimumLevel") ?? 0;
        var manaCost = spell.Number("manaCost") ?? 0;
        var castTimeRounds = spell.Number("castTimeRounds") ?? 0;
        var waitStateRounds = spell.Number("waitStateRounds") ?? 0;
        var targetType = spell.Text("targetType");
        var position = spell.Text("minimumPosition");
        var restrictions = ReadRestrictions(spell);
        var mechanics = ReadMechanics(spell);
        var effects = spell.Typed("effects", JsonValueKind.Array, "a list of effects");
        spell.Unknown();

        // Names only: Enum.TryParse would also accept numbers ("999" = undefined)
        var minimumPosition = new Position?[] { Position.Fighting, Position.Standing }.FirstOrDefault(
            allowed => string.Equals(allowed.ToString(), position, StringComparison.OrdinalIgnoreCase));
        var metadata = new SpellMetadata(
            id, name ?? string.Empty, description ?? string.Empty, type ?? string.Empty, school ?? string.Empty,
            minimumLevel, manaCost, castTimeRounds, waitStateRounds, targetType ?? "Self",
            minimumPosition ?? Position.Standing, restrictions, mechanics,
            ReadEffects(effects) ?? AdaptHealingFormula(mechanics) ?? AdaptOldBuff(id, mechanics))
        {
            // Both ways to write a heal or a timed affect: neither wins, and the spell can't be cast until one goes
            ContentProblems =
            [
                .. effects != null && mechanics?.HealingFormula != null
                    ?
                    [
                        new ContentProblem("mechanics.healingFormula",
                            "it has effects and a mechanics.healingFormula, the old way to write a heal; keep one")
                    ]
                    : Array.Empty<ContentProblem>(),
                .. OldBuffConflicts(id, effects, mechanics),
                .. KindsWrittenTwice(effects)
            ]
        };
        return (metadata, written, name, minimumPosition is null ? position ?? string.Empty : null);
    }

    private static Dictionary<string, ClassSpellRestriction> ReadRestrictions(JsonFields spell)
    {
        var restrictions = new Dictionary<string, ClassSpellRestriction>();
        var at = spell.At("classRestrictions");
        if (spell.Typed("classRestrictions", JsonValueKind.Array, "a list of class restrictions") is not { } list)
        {
            return restrictions;
        }

        foreach (var (entry, index) in list.EnumerateArray().Select((entry, index) => (entry, index)))
        {
            if (entry.ValueKind != JsonValueKind.Object)
            {
                spell.Error($"{at}[{index}]",
                    $"is {ContentProblem.Written(entry)}; it takes an object with class, minLevel, maxProficiency and difficulty");
                continue;
            }

            var restriction = spell.Inner(entry, $"{at}[{index}]", "a class restriction");
            var name = restriction.Text("class");
            var minLevel = restriction.NumberOrNull("minLevel");
            var maxProficiency = restriction.Number("maxProficiency") ?? 0;
            var difficulty = restriction.Number("difficulty") ?? 0;
            restriction.Unknown();
            if (!string.IsNullOrWhiteSpace(name))
            {
                restrictions[name] = new ClassSpellRestriction(minLevel, maxProficiency, difficulty);
            }
        }

        return restrictions;
    }

    private static SpellMechanics? ReadMechanics(JsonFields spell)
    {
        if (spell.Typed("mechanics", JsonValueKind.Object, "an object") is not { } written)
        {
            return null;
        }

        var mechanics = spell.Inner(written, spell.At("mechanics"), "mechanics");
        var read = new SpellMechanics
        {
            DamageFormula = mechanics.Text("damageFormula"),
            HealingFormula = mechanics.Text("healingFormula"),
            DurationFormula = mechanics.Text("durationFormula"),
            ArmorClassBonusFormula = mechanics.Text("armorClassBonusFormula"),
            HitrollBonusFormula = mechanics.Text("hitrollBonusFormula"),
            DamrollBonusFormula = mechanics.Text("damrollBonusFormula"),
            StrengthBonusFormula = mechanics.Text("strengthBonusFormula"),
            SavingMagicBonusFormula = mechanics.Text("savingMagicBonusFormula"),
            Note = mechanics.Text("note")
        };
        mechanics.Unknown();
        return read;
    }

    /// <summary>
    /// A spell's effects with every field as written, as JSON, so that what the engine can't run is reported rather
    /// than lost. Null if the spell has none, as content written before effects. The kind reads the fields, nulls and
    /// names written twice included.
    /// </summary>
    private static IReadOnlyList<SpellEffect>? ReadEffects(JsonElement? effects) =>
        effects?.EnumerateArray().Select(ReadEffect).ToList();

    /// <summary>
    /// An effect whose kind is written twice, a null copy included: JSON readers disagree on which counts, so neither
    /// does. Every other field written twice is its kind's to tell.
    /// </summary>
    private static IEnumerable<ContentProblem> KindsWrittenTwice(JsonElement? effects) =>
        effects is { } list
            ? list.EnumerateArray()
                .Select((effect, index) => (effect, index))
                .Where(effect => effect.effect.ValueKind == JsonValueKind.Object
                                 && effect.effect.EnumerateObject().Count(field => field.Name == "kind") > 1)
                .Select(effect => new ContentProblem($"effects[{effect.index}].kind", $"effects[{effect.index}] has kind twice"))
            : [];

    private static SpellEffect ReadEffect(JsonElement effect, int index)
    {
        string? kind = null;
        var parameters = new List<KeyValuePair<string, JsonElement>>();
        if (effect.ValueKind == JsonValueKind.Object)
        {
            foreach (var field in effect.EnumerateObject())
            {
                if (field.Name != "kind")
                {
                    parameters.Add(KeyValuePair.Create(field.Name, field.Value.Clone()));
                }
                else if (field.Value.ValueKind != JsonValueKind.Null)
                {
                    kind = field.Value.ValueKind == JsonValueKind.String
                        ? field.Value.GetString()!
                        : field.Value.GetRawText();
                }
            }
        }

        return new SpellEffect(kind, parameters, $"effects[{index}]");
    }

    /// <summary>
    /// One JSON object's fields, each read once by its name, without regard to case as the spell file always was. A
    /// field written twice, or of the wrong JSON type, is an error, and reads as not written; a null one reads as not
    /// written. <see cref="Unknown"/> then tells each field nothing read.
    /// </summary>
    /// <param name="at">Where the object is, e.g. "spells[1].mechanics", or "" for the file itself</param>
    /// <param name="owner">What the object is, for an unknown field: "a spell"</param>
    /// <param name="error">Where each error goes, by its path</param>
    private sealed class JsonFields(JsonElement written, string at, string owner, Action<string, string> error)
    {
        private readonly HashSet<string> _read = new(StringComparer.OrdinalIgnoreCase);

        public string At(string name) => at.Length == 0 ? name : $"{at}.{name}";

        public void Error(string path, string message) => error(path.Length == 0 ? at : path, message);

        /// <summary>An object inside this one, whose errors go where this one's do.</summary>
        public JsonFields Inner(JsonElement value, string path, string what) => new(value, path, what, error);

        public bool Has(string name) => Written(name).Any();

        /// <summary>A whole number; null if not written.</summary>
        public int? Number(string name) => Value(name) is { } value ? WholeNumber(name, value, "a whole number") : null;

        /// <summary>A whole number, or null, written or not.</summary>
        public int? NumberOrNull(string name) => Value(name) is { ValueKind: not JsonValueKind.Null } value
            ? WholeNumber(name, value, "a whole number, or null")
            : null;

        public string? Text(string name) => Typed(name, JsonValueKind.String, "text")?.GetString();

        /// <summary>A value of that JSON type; null if not written, or written as null where that is allowed.</summary>
        public JsonElement? Typed(string name, JsonValueKind kind, string takes, bool orNull = true)
        {
            switch (Value(name))
            {
                case null:
                case { ValueKind: JsonValueKind.Null } when orNull:
                    return null;
                case { } value when value.ValueKind == kind:
                    return value;
                case { } value:
                    error(At(name), $"is {ContentProblem.Written(value)}; it takes {takes}");
                    return null;
            }
        }

        /// <summary>Every field nothing read, once each.</summary>
        public void Unknown()
        {
            foreach (var name in written.EnumerateObject().Select(field => field.Name)
                         .Where(name => !_read.Contains(name)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                error(At(name), $"isn't a field of {owner}");
            }
        }

        private JsonElement? Value(string name)
        {
            _read.Add(name);
            var copies = Written(name).ToList();
            if (copies.Count > 1)
            {
                error(At(name), "is written twice; JSON readers disagree on which counts, so neither does");
                return null;
            }

            return copies.Count == 1 ? copies[0] : null;
        }

        private IEnumerable<JsonElement> Written(string name) => written.EnumerateObject()
            .Where(field => string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase))
            .Select(field => field.Value);

        private int? WholeNumber(string name, JsonElement value, string takes)
        {
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
            {
                return number;
            }

            error(At(name), $"is {ContentProblem.Written(value)}; it takes {takes}");
            return null;
        }
    }
}

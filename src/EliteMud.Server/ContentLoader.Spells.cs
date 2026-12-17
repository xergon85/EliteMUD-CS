using System.Text.Json;
using EliteMud.Application.Spells;
using EliteMud.Application.World.Validation;
using EliteMud.Game;
using Microsoft.Extensions.Logging;

namespace EliteMud.Server;

/// <summary>The spells the spell files define that can be used, every finding about them, and how many files they left out.</summary>
internal sealed record SpellFile(
    IReadOnlyDictionary<int, SpellMetadata> Spells, IReadOnlyList<SpellFinding> Findings, int LeftOut);

/// <summary>
/// The reader of content/rules/spells: one spell per file, in any folder (<see cref="ContentDiscovery"/>). It checks
/// each file's version and shape, each field's JSON type, and fields nothing reads or written twice, in class
/// restrictions and mechanics too. An effect is kept as written, for its kind to bind (<see cref="SpellEffect"/>); the
/// old ways to write a heal or a timed affect go through their adapters. A file with an error is left out, and so is
/// every file whose id another file has. The old file of every spell, spells/spells.json, is no longer read.
/// </summary>
internal static partial class ContentLoader
{
    private const string SpellsTree = "rules/spells";
    private const string OldSpellsFile = "spells/spells.json";

    private static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];

    /// <summary>The spells the files define that can be used, each finding logged.</summary>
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

        log.LogInformation("Loaded {Count} spell definitions from {Path}", file.Spells.Count, SpellsTree);
        return file.Spells;
    }

    /// <summary>The spell files read and checked, without logging: startup and --validate report the findings.</summary>
    public static SpellFile ReadSpells(string contentRoot)
    {
        var findings = new List<SpellFinding>();
        var oldFile = File.Exists(Path.Combine(contentRoot, OldSpellsFile));
        if (oldFile)
        {
            findings.Add(new SpellFinding(ContentSeverity.Error, SpellFinding.OldSpellFile, OldSpellsFile, "", null,
                null, "is no longer read: each spell is a file of its own under rules/spells/ now " +
                      "(docs/content-schema.md, Spells)"));
        }

        var found = ContentDiscovery.Find(contentRoot, SpellsTree);
        findings.AddRange(found.Failures.Select(failure => new SpellFinding(
            ContentSeverity.Error, SpellFinding.MalformedFile, failure.Path, "", null, null, failure.Reason)));
        // The old file's error already says where the spells go
        if (!oldFile && found.Failures.Count == 0 && found.Files.Count == 0)
        {
            findings.Add(new SpellFinding(ContentSeverity.Warning, SpellFinding.LeftOut, SpellsTree, "", null, null,
                found.Found
                    ? "has no spell file, so the content defines no spell"
                    : "isn't there, so the content defines no spell"));
        }

        var spells = new Dictionary<int, SpellMetadata>();
        var claims = new List<IdClaim>();
        var leftOut = 0;
        foreach (var file in found.Files)
        {
            var (spell, claim, fileFindings) = ReadSpellFile(file);
            findings.AddRange(fileFindings);
            if (claim is not null)
            {
                claims.Add(claim with { Kept = spell is not null });
            }

            if (spell is null)
            {
                leftOut++;
                continue;
            }

            spells[spell.Id] = spell;
        }

        // Neither file order nor folders pick one: a move would change what a saved spell does
        foreach (var claimed in claims.GroupBy(claim => claim.Id).Select(claimed => claimed.ToList())
                     .Where(claimed => claimed.Count > 1))
        {
            foreach (var claim in claimed)
            {
                var more = claimed.Count - 4;
                var others = string.Join(", ", claimed.Where(other => other != claim).Take(3).Select(other => other.File))
                             + (more > 0 ? $" and {more} more" : "");
                findings.Add(new SpellFinding(ContentSeverity.Error, SpellFinding.DuplicateId, claim.File,
                    claim.IdAt, claim.Id, claim.Name,
                    $"is {claim.Id}, as at {others}; no spell with this id counts until only one has it"));
            }

            spells.Remove(claimed[0].Id);
            leftOut += claimed.Count(claim => claim.Kept);
        }

        return new SpellFile(spells, findings, leftOut);
    }

    /// <summary>
    /// One spell file: the spell if it can be used, the id it claims if it can be read, and what was found. A file of
    /// another version is told and read no further.
    /// </summary>
    private static (SpellMetadata? Spell, IdClaim? Claim, List<SpellFinding> Findings) ReadSpellFile(ContentFile file)
    {
        var findings = new List<SpellFinding>();
        void FileError(string message) => findings.Add(new SpellFinding(
            ContentSeverity.Error, SpellFinding.MalformedFile, file.Path, "", null, null, message));

        JsonDocument document;
        try
        {
            // The bytes, so UTF-8 that isn't valid is found rather than read as a replacement character
            var bytes = File.ReadAllBytes(file.FullPath);
            document = JsonDocument.Parse(bytes.AsMemory(bytes.AsSpan().StartsWith(Utf8Bom) ? Utf8Bom.Length : 0));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            FileError($"can't be read: {error.Message}");
            return (null, null, findings);
        }
        catch (JsonException error)
        {
            FileError($"isn't JSON at line {error.LineNumber + 1}, column {error.BytePositionInLine + 1}: " +
                      error.Message.Split(" LineNumber:")[0]);
            return (null, null, findings);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                FileError($"is {ContentProblem.Written(root)}; it takes an object, one spell");
                return (null, null, findings);
            }

            var errors = new List<(string At, string Message)>();
            var fields = new JsonFields(root, "", "a spell", (path, message) => errors.Add((path, message)));
            var (claimedId, idField) = ClaimedId(root);
            SpellMetadata? spell = null;
            int? id = claimedId;
            string? name = null;
            (string Written, string At)? position = null;
            if (Version(fields))
            {
                (spell, id, name, position) = ReadSpell(fields);
            }

            SpellFinding Found(ContentSeverity severity, string category, string path, string message) =>
                new(severity, category, file.Path, path, id, name, message);

            findings.AddRange(errors.Select(error =>
                Found(ContentSeverity.Error, SpellFinding.MalformedSpell, error.At, error.Message)));
            var claim = claimedId is { } claimed and >= 1 ? new IdClaim(claimed, file.Path, idField, name) : null;
            if (spell is null || errors.Count > 0)
            {
                return (null, claim, findings);
            }

            if (spell.Id < 1)
            {
                findings.Add(Found(ContentSeverity.Warning, SpellFinding.LeftOut, fields.At("id"),
                    $"is {spell.Id}; spells are numbered from 1. Left out."));
                return (null, claim, findings);
            }

            if (position is not null)
            {
                findings.Add(Found(ContentSeverity.Warning, SpellFinding.DefaultUsed, position.Value.At,
                    $"has no valid minimumPosition ('{position.Value.Written}'); using Standing."));
            }

            return (spell with { Source = new ContentSource(file.Path) }, claim, findings);
        }
    }

    /// <summary>A file's claim to an id, whether or not the file can be used.</summary>
    /// <param name="IdAt">Its id field's name, as written</param>
    /// <param name="Kept">Whether the spell would be used if no other file had its id</param>
    private sealed record IdClaim(int Id, string File, string IdAt, string? Name, bool Kept = false);

    /// <summary>
    /// Whether the file says it is version 1, the version this reader reads; if not, an error at its version. Nothing
    /// is guessed from the file's shape.
    /// </summary>
    private static bool Version(JsonFields spell)
    {
        if (!spell.Has("version"))
        {
            spell.Error("", "has no version; a spell file is version 1");
            return false;
        }

        switch (spell.Value("version"))
        {
            case { ValueKind: JsonValueKind.Number } version when version.TryGetInt32(out var number) && number == 1:
                return true;
            case { } version:
                spell.Error(spell.At("version"), $"is {ContentProblem.Written(version)}; a spell file is version 1");
                return false;
            default:
                return false; // written twice, which is told
        }
    }

    /// <summary>
    /// The id an entry claims, broken or not, and its field's name as first written: what every field named id says,
    /// if they all say one whole number. A name
    /// that can't be read as text names no id.
    /// </summary>
    private static (int? Id, string Field) ClaimedId(JsonElement entry)
    {
        var fields = entry.EnumerateObject()
            .Where(field => string.Equals(ReadableName(field), "id", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var ids = fields
            .Select(field => field.Value.ValueKind == JsonValueKind.Number && field.Value.TryGetInt32(out var id)
                ? id
                : (int?)null)
            .Distinct()
            .ToList();
        return (ids is [{ } only] ? only : null, fields is [var first, ..] ? first.Name : "id");
    }

    /// <summary>A field's name, or null if it isn't valid Unicode.</summary>
    private static string? ReadableName(JsonProperty field)
    {
        try
        {
            return field.Name;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private const string BrokenTextMessage = "is text that isn't valid Unicode, such as a lone \\uD800";

    /// <summary>
    /// The first place in a value, a name or text anywhere in it, that isn't valid Unicode (bytes that aren't UTF-8, or
    /// an escaped lone surrogate, which JSON allows and reading it as text refuses); null if none. Effects are checked
    /// so before their kinds read them.
    /// </summary>
    private static string? BrokenText(JsonElement value, string at)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                return value.EnumerateObject()
                    .Select(field => ReadableName(field) is { } name ? BrokenText(field.Value, $"{at}.{name}") : at)
                    .FirstOrDefault(broken => broken != null);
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
    private static (SpellMetadata Spell, int? Id, string? Name, (string Written, string At)? Position) ReadSpell(
        JsonFields spell)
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
        // Names only, as for minimumPosition: Enum.TryParse would take "999" too, and casting parses it
        if (targetType is not null && !Enum.GetNames<SpellTargetType>()
                .Contains(targetType, StringComparer.OrdinalIgnoreCase))
        {
            spell.Error(spell.At("targetType"),
                $"is '{targetType}'; it takes one of {string.Join(", ", Enum.GetNames<SpellTargetType>())}");
        }

        var position = spell.Text("minimumPosition");
        var restrictions = ReadRestrictions(spell);
        var mechanics = ReadMechanics(spell);
        var effects = spell.Typed("effects", JsonValueKind.Array, "a list of effects");
        if (effects is { } list && BrokenText(list, spell.At("effects")) is { } broken)
        {
            spell.Error(broken, BrokenTextMessage);
            effects = null;
        }

        spell.Unknown();

        // Names only: Enum.TryParse would also accept numbers ("999" = undefined)
        var minimumPosition = new Position?[] { Position.Fighting, Position.Standing }.FirstOrDefault(
            allowed => string.Equals(allowed.ToString(), position, StringComparison.OrdinalIgnoreCase));
        var metadata = new SpellMetadata(
            id, name ?? string.Empty, description ?? string.Empty, type ?? string.Empty, school ?? string.Empty,
            minimumLevel, manaCost, castTimeRounds, waitStateRounds, targetType ?? "Self",
            minimumPosition ?? Position.Standing, restrictions, mechanics,
            ReadEffects(effects, spell.Spelled("effects")) ?? AdaptHealingFormula(mechanics) ?? AdaptOldBuff(id, mechanics))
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
                .. KindsWrittenTwice(effects, spell.Spelled("effects"))
            ],
            // Self when not written, as for any spell; a spell that needs another target says so
            TargetTypeLeftOut = spell.Kind("targetType") switch
            {
                JsonValueKind.Undefined => "is missing",
                JsonValueKind.Null => "is null",
                _ => null
            },
            FieldNames = spell.Names()
        };
        return (metadata, written, name,
            minimumPosition is null ? (position ?? string.Empty, spell.At("minimumPosition")) : null);
    }

    private static Dictionary<string, ClassSpellRestriction> ReadRestrictions(JsonFields spell)
    {
        // Ordinal, as classes are looked up: a class restricted twice is an error, so entry order picks nothing
        var restrictions = new Dictionary<string, ClassSpellRestriction>(StringComparer.Ordinal);
        var firstAt = new Dictionary<string, int>(StringComparer.Ordinal);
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
            // A restriction for no class would be dropped, and the spell quietly learnable by fewer classes
            var noClass = name is not null
                ? string.IsNullOrWhiteSpace(name) ? "is blank; it takes the name of a class" : null
                : restriction.Kind("class") switch
                {
                    JsonValueKind.Undefined => "has no class; a class restriction names the class it is for",
                    JsonValueKind.Null => "is null; it takes the name of a class",
                    _ => null // of another type or written twice, which is told already
                };
            if (noClass is not null)
            {
                spell.Error(restriction.At("class"), noClass);
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            if (firstAt.TryGetValue(name, out var first))
            {
                spell.Error(restriction.At("class"),
                    $"is '{name}', already restricted at {spell.Spelled("classRestrictions")}[{first}]");
                continue;
            }

            firstAt[name] = index;
            restrictions[name] = new ClassSpellRestriction(minLevel, maxProficiency, difficulty);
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
    /// <param name="listed">The list's name as written: "effects", or "Effects"</param>
    private static IReadOnlyList<SpellEffect>? ReadEffects(JsonElement? effects, string listed) =>
        effects?.EnumerateArray().Select((effect, index) => ReadEffect(effect, $"{listed}[{index}]")).ToList();

    /// <summary>
    /// An effect whose kind is written twice, a null copy included: JSON readers disagree on which counts, so neither
    /// does. Every other field written twice is its kind's to tell.
    /// </summary>
    private static IEnumerable<ContentProblem> KindsWrittenTwice(JsonElement? effects, string listed) =>
        effects is { } list
            ? list.EnumerateArray()
                .Select((effect, index) => (effect, index))
                .Where(effect => effect.effect.ValueKind == JsonValueKind.Object
                                 && effect.effect.EnumerateObject().Count(field => field.Name == "kind") > 1)
                .Select(effect => new ContentProblem(
                    $"{listed}[{effect.index}].kind", $"{listed}[{effect.index}] has kind twice"))
            : [];

    private static SpellEffect ReadEffect(JsonElement effect, string at)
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

        return new SpellEffect(kind, parameters, at);
    }

    /// <summary>
    /// One JSON object's fields, each read once by its name, without regard to case as the spell file always was. A
    /// field written twice, or of the wrong JSON type, is an error, and reads as not written; a null one reads as not
    /// written. <see cref="Unknown"/> then tells each field nothing read.
    /// </summary>
    /// <param name="at">Where the object is, e.g. "mechanics", or "" for the spell itself</param>
    /// <param name="owner">What the object is, for an unknown field: "a spell"</param>
    /// <param name="error">Where each error goes, by its path</param>
    private sealed class JsonFields(JsonElement written, string at, string owner, Action<string, string> error)
    {
        private readonly HashSet<string> _read = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The path to a field, spelled as written (its first copy), or as named if it isn't written.</summary>
        public string At(string name) => at.Length == 0 ? Spelled(name) : $"{at}.{Spelled(name)}";

        /// <summary>Each field's name as written (its first copy), by name without regard to case.</summary>
        public IReadOnlyDictionary<string, string> Names()
        {
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in written.EnumerateObject().Select(ReadableName).OfType<string>())
            {
                names.TryAdd(name, name);
            }

            return names;
        }

        /// <summary>A field's name as written (its first copy), or as named if it isn't written.</summary>
        public string Spelled(string name) => written.EnumerateObject().Select(ReadableName)
            .FirstOrDefault(field => string.Equals(field, name, StringComparison.OrdinalIgnoreCase)) ?? name;

        public void Error(string path, string message) => error(path.Length == 0 ? at : path, message);

        /// <summary>An object inside this one, whose errors go where this one's do.</summary>
        public JsonFields Inner(JsonElement value, string path, string what) => new(value, path, what, error);

        public bool Has(string name) => Written(name).Any();

        /// <summary>The JSON type a field is written as: Undefined if it isn't written, null if written twice.</summary>
        public JsonValueKind? Kind(string name) => Written(name).ToList() switch
        {
            [] => JsonValueKind.Undefined,
            [var only] => only.ValueKind,
            _ => null
        };

        /// <summary>A whole number; null if not written.</summary>
        public int? Number(string name) => Value(name) is { } value ? WholeNumber(name, value, "a whole number") : null;

        /// <summary>A whole number, or null, written or not.</summary>
        public int? NumberOrNull(string name) => Value(name) is { ValueKind: not JsonValueKind.Null } value
            ? WholeNumber(name, value, "a whole number, or null")
            : null;

        public string? Text(string name)
        {
            try
            {
                return Typed(name, JsonValueKind.String, "text")?.GetString();
            }
            catch (InvalidOperationException)
            {
                error(At(name), BrokenTextMessage);
                return null;
            }
        }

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

        /// <summary>Every field nothing read, once each, and each name that can't be read.</summary>
        public void Unknown()
        {
            foreach (var name in written.EnumerateObject().Select(ReadableName)
                         .Where(name => name is null || !_read.Contains(name)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                error(name is null ? at : At(name),
                    name is null ? "has a field name that isn't valid Unicode, such as a lone \\uD800" : $"isn't a field of {owner}");
            }
        }

        /// <summary>A value, of any JSON type; null if not written, or written twice.</summary>
        public JsonElement? Value(string name)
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
            .Where(field => string.Equals(ReadableName(field), name, StringComparison.OrdinalIgnoreCase))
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

using System.Text.Json;
using EliteMud.Application.Spells;
using EliteMud.Application.World.Validation;
using EliteMud.Game;
using Microsoft.Extensions.Logging;

namespace EliteMud.Server;

/// <summary>
/// The spells the spell files define that can be used, every finding about them, how many files they left out, and what
/// every file says it is.
/// </summary>
internal sealed record SpellFile(
    IReadOnlyDictionary<int, SpellMetadata> Spells, AbilityCatalog<SpellId> Catalog,
    IReadOnlyList<SpellFinding> Findings, int LeftOut, IReadOnlyList<ContentLoader.AbilityFileIdentity> Claims)
{
    /// <summary>What each file calls its spell, by number, those of the files left out too.</summary>
    public IReadOnlyDictionary<SpellId, string> Names { get; } = Claims
        .Where(claim => claim.Id is >= 1 && !string.IsNullOrWhiteSpace(claim.Name))
        .DistinctBy(claim => claim.Id)
        .ToDictionary(claim => new SpellId(claim.Id!.Value), claim => claim.Name!);
}

/// <summary>
/// The reader of content/rules/spells: one spell per file, in any folder (<see cref="ContentDiscovery"/>). It checks
/// each file's version and shape, each field's JSON type, and fields nothing reads or written twice, in class
/// restrictions and mechanics too. An effect is kept as written, for its kind to bind (<see cref="SpellEffect"/>); the
/// old ways to write a heal or a timed affect go through their adapters. A file with an error is left out, and so is
/// every file whose id or slug another spell has, which stops the server (<see cref="AbilityClashes"/>). The old file
/// of every spell, spells/spells.json, is no longer read.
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

        var entries = new List<(AbilityFileIdentity Identity, SpellMetadata? Definition)>();
        var claims = new List<AbilityFileIdentity>();
        foreach (var file in found.Files)
        {
            var (spell, claim, kept, fileFindings) = ReadSpellFile(file);
            findings.AddRange(fileFindings);
            if (claim is not null)
            {
                claims.Add(claim);
                if (kept)
                {
                    entries.Add((claim, spell));
                }
            }
        }

        var repeated = RepeatedFiles(claims);
        entries.RemoveAll(entry => repeated.Contains(entry.Identity.File));
        var spells = entries.Select(entry => entry.Definition).OfType<SpellMetadata>().ToDictionary(spell => spell.Id);
        var catalog = new AbilityCatalog<SpellId>(
            entries.Select(entry => entry.Identity.ToEntry(new SpellId(entry.Identity.Id!.Value))));
        return new SpellFile(spells, catalog, findings, found.Files.Count - entries.Count, claims);
    }

    /// <summary>
    /// One spell file: the spell if it can be used, the id it claims if it can be read, and what was found. A file of
    /// another version is told and read no further.
    /// </summary>
    private static (SpellMetadata? Spell, AbilityFileIdentity? Claim, bool Kept, List<SpellFinding> Findings)
        ReadSpellFile(ContentFile file)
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
            return (null, null, false, findings);
        }
        catch (JsonException error)
        {
            FileError($"isn't JSON at line {error.LineNumber + 1}, column {error.BytePositionInLine + 1}: " +
                      error.Message.Split(" LineNumber:")[0]);
            return (null, null, false, findings);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                FileError($"is {ContentProblem.Written(root)}; it takes an object, one spell");
                return (null, null, false, findings);
            }

            var errors = new List<(string At, string Message)>();
            var fields = new JsonFields(root, "", "a spell", (path, message) => errors.Add((path, message)));
            var claim = ReadVersionedIdentity(fields, file.Path, "spell", Version(fields));
            SpellMetadata? spell = null;
            (string Written, string At)? position = null;
            if (claim.Status == AbilityStatus.Planned)
            {
                fields.Unknown("is forbidden for planned entries");
            }
            else if (claim.Status is not null)
            {
                (spell, position) = ReadSpell(fields, claim.Id.GetValueOrDefault(), claim.Name ?? string.Empty);
            }

            SpellFinding Found(ContentSeverity severity, string category, string path, string message) =>
                new(severity, category, file.Path, path, claim.Id, claim.Name, message);

            findings.AddRange(errors.Select(error =>
                Found(ContentSeverity.Error, SpellFinding.MalformedSpell, error.At, error.Message)));
            if (claim.Status is null || errors.Count > 0)
            {
                return (null, claim, false, findings);
            }

            if (claim.Id is not >= 1)
            {
                findings.Add(Found(ContentSeverity.Warning, SpellFinding.LeftOut, claim.IdAt,
                    $"is {claim.Id}; spells are numbered from 1. Left out."));
                return (null, claim, false, findings);
            }

            if (position is not null)
            {
                findings.Add(Found(ContentSeverity.Warning, SpellFinding.DefaultUsed, position.Value.At,
                    $"has no valid minimumPosition ('{position.Value.Written}'); using Standing."));
            }

            return (spell is null ? null : spell with
            {
                Source = new ContentSource(file.Path),
                Status = claim.Status.Value
            }, claim, true, findings);
        }
    }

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

    private static (SpellMetadata Spell, (string Written, string At)? Position) ReadSpell(
        JsonFields spell, int id, string name)
    {
        var description = spell.Text("description");
        var type = spell.Text("type");
        var school = spell.Text("school");
        var minimumLevel = spell.Number("minimumLevel") ?? 0;
        var manaCost = spell.Number("manaCost") ?? 0;
        var castTimeRounds = spell.Number("castTimeRounds") ?? 0;
        var waitStateRounds = spell.NumberFrom0("waitStateRounds") ?? 0;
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
            id, name, description ?? string.Empty, type ?? string.Empty, school ?? string.Empty,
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
        return (metadata,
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
}

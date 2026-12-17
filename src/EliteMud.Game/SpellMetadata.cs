using System.Text.Json;

namespace EliteMud.Game;

/// <summary>
/// Metadata for a spell loaded from content/spells/spells.json
/// Contains static spell properties like name, description, class restrictions, and mechanics.
/// </summary>
public sealed record SpellMetadata(
    int Id,
    string Name,
    string Description,
    string Type,
    string School,
    int MinimumLevel,
    int ManaCost,
    int CastTimeRounds,
    int WaitStateRounds,
    string TargetType,
    Position MinimumPosition,
    IReadOnlyDictionary<string, ClassSpellRestriction> ClassRestrictions,
    SpellMechanics? Mechanics,
    IReadOnlyList<SpellEffect>? Effects = null)
{
    /// <summary>What the content says that can't be read one way only; a spell with any can't be cast.</summary>
    public IReadOnlyList<ContentProblem> ContentProblems { get; init; } = [];

    /// <summary>Where the content defines it, if it was read from a file.</summary>
    public ContentSource? Source { get; init; }

    /// <summary>
    /// "is missing" or "is null" when the content wrote no target, so <see cref="TargetType"/> is Self by default, which
    /// a spell that needs another target must not take; otherwise null.
    /// </summary>
    public string? TargetTypeLeftOut { get; init; }

    /// <summary>Its fields' names as written, by name without regard to case, if it was read from content.</summary>
    public IReadOnlyDictionary<string, string> FieldNames { get; init; } = new Dictionary<string, string>();

    /// <summary>A field's name as the content wrote it ("TargetType"), or as named if it didn't.</summary>
    public string WrittenAs(string field) => FieldNames.GetValueOrDefault(field, field);
}

/// <summary>Where a definition is written: its file, relative to the content folder, and its path in it.</summary>
/// <param name="File">e.g. "spells/spells.json"</param>
/// <param name="Path">e.g. "spells[1]"</param>
public sealed record ContentSource(string File, string Path);

/// <summary>Something wrong in what the content wrote.</summary>
/// <param name="Path">Where, inside the definition: "effects[0].renewel", or "" for the definition itself</param>
/// <param name="Message">What is wrong, for builders, e.g. "effects[0] (apply_affect) has 'renewel', which ..."</param>
public sealed record ContentProblem(string Path, string Message)
{
    /// <summary>What the content wrote, as a problem names it: "an object", "a list", "text", or the value itself.</summary>
    public static string Written(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => "an object",
        JsonValueKind.Array => "a list",
        JsonValueKind.String => "text",
        _ => value.GetRawText()
    };
}

/// <summary>
/// One thing a spell does, as the content writes it: its kind, such as heal, and its other fields, such as the heal's
/// amount, each as its JSON, so a number stays a number and text stays text until the kind reads it. Every field is
/// kept as written, in order, a name written twice included, so the kind can say so.
/// </summary>
/// <param name="At">Where it is in the spell: "effects[0]", or the older field it was adapted from</param>
/// <param name="Adapted">Whether the loader made it from content written before effects, rather than read it</param>
/// <param name="From">For an adapted effect, the older field each of its parts was made from, by path</param>
public sealed record SpellEffect(
    string? Kind, IReadOnlyList<KeyValuePair<string, JsonElement>> Fields, string At, bool Adapted = false,
    IReadOnlyDictionary<string, string>? From = null)
{
    /// <summary>
    /// Where a part of it is written, by its path in the effect ("" for the effect itself, "amount",
    /// "modifiers[0].modifier"): "effects[0].amount", or for an adapted effect the older field it was made from,
    /// or else <see cref="At"/>.
    /// </summary>
    public string Locate(string path) => Adapted
        ? From?.GetValueOrDefault(path) ?? At
        : path.Length == 0 ? At : $"{At}.{path}";
}

/// <summary>
/// Class-specific restrictions for learning and casting a spell
/// </summary>
public sealed record ClassSpellRestriction(
    int? MinLevel,
    int MaxProficiency,
    int Difficulty);

/// <summary>
/// Spell mechanics data (formulas for damage, healing, duration, etc.)
/// Stored as raw JSON-compatible objects for flexibility
/// </summary>
public sealed class SpellMechanics
{
    public string? DamageFormula { get; init; }
    /// <summary>How content written before effects heals: the loader makes it one heal effect with this amount.</summary>
    public string? HealingFormula { get; init; }
    public string? DurationFormula { get; init; }
    public string? ArmorClassBonusFormula { get; init; }
    public string? HitrollBonusFormula { get; init; }
    public string? DamrollBonusFormula { get; init; }
    public string? StrengthBonusFormula { get; init; }
    public string? SavingMagicBonusFormula { get; init; }
    public string? Note { get; init; }
}

/// <summary>
/// Spell target types
/// </summary>
public enum SpellTargetType
{
    Self,
    SingleEnemy,
    SingleAlly,
    AreaEnemy,
    AreaAlly,
    Room
}

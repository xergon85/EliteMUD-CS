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
    public IReadOnlyList<string> ContentProblems { get; init; } = [];
}

/// <summary>
/// One thing a spell does, as the content writes it: its kind, such as heal, and its other fields, such as the heal's
/// amount, each as its JSON, so a number stays a number and text stays text until the kind reads it. Every field is
/// kept as written, in order, a name written twice included, so the kind can say so.
/// </summary>
/// <param name="At">Where it is in the spell: "effects[0]", or the older field it was adapted from</param>
/// <param name="Adapted">Whether the loader made it from content written before effects, rather than read it</param>
public sealed record SpellEffect(
    string? Kind, IReadOnlyList<KeyValuePair<string, JsonElement>> Fields, string At, bool Adapted = false)
{
    /// <summary>
    /// Where a field is: "effects[0].amount", or for an effect adapted from one older field, that field.
    /// </summary>
    public string Locate(string field) => Adapted ? At : $"{At}.{field}";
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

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
    IReadOnlyList<SpellEffect>? Effects = null);

/// <summary>
/// One thing a spell does, as the content writes it: its kind, such as heal, and its other fields, such as the heal's
/// amount. Fields that aren't text are kept as their JSON.
/// </summary>
public sealed record SpellEffect(string? Kind, IReadOnlyDictionary<string, string> Parameters);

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
    /// <summary>How content written before effects heals: read as one heal with this amount.</summary>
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

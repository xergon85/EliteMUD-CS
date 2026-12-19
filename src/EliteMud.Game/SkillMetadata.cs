namespace EliteMud.Game;

/// <summary>
/// Metadata for a skill loaded from an individual file under content/rules/skills/.
/// Contains static skill properties like name, description, class restrictions, and mechanics.
/// </summary>
public sealed record SkillMetadata(
    SkillId Id,
    string Name,
    IReadOnlyList<string> Aliases,
    string Description,
    string Type,
    string Category,
    int MinimumLevel,
    int WaitStateRounds,
    int SkillgainCooldown,
    IReadOnlyDictionary<string, ClassSkillRestriction> ClassRestrictions,
    SkillMechanics? Mechanics)
{
    /// <summary>Where this definition came from, if read from a content file.</summary>
    public ContentSource? Source { get; init; }

    public AbilityStatus Status { get; init; } = AbilityStatus.Active;

    /// <summary>Field spellings as written in the root document.</summary>
    public IReadOnlyDictionary<string, string> FieldNames { get; init; } = new Dictionary<string, string>();
}

/// <summary>
/// Class-specific restrictions for learning and using a skill
/// </summary>
public sealed record ClassSkillRestriction(
    int? MinLevel,
    int MaxProficiency,
    int Difficulty,
    string? SourcePath = null);

/// <summary>
/// Skill mechanics data (formulas, requirements, effects)
/// Stored as raw JSON-compatible objects for flexibility
/// </summary>
public sealed class SkillMechanics
{
    public string? DamageFormula { get; init; }
    public string? DamageMultiplierFormula { get; init; }
    public string? HitFormula { get; init; }
    public string? ActivationFormula { get; init; }
    public string? EffectFormula { get; init; }
    public IReadOnlyList<SkillRequirement>? Requirements { get; init; }
    public IReadOnlyList<SkillEffect>? Effects { get; init; }
    public string? Note { get; init; }

    /// <summary>Mechanics field spellings as written, for content diagnostics.</summary>
    public IReadOnlyDictionary<string, string> FieldNames { get; init; } = new Dictionary<string, string>();

    public string WrittenAs(string field) => FieldNames.GetValueOrDefault(field, field);
}

/// <summary>
/// A requirement for using a skill (position, equipment, victim state, etc.)
/// </summary>
public sealed class SkillRequirement
{
    public string Type { get; init; } = string.Empty;
    public string Value { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public bool Implemented { get; init; } = true;
}

/// <summary>
/// An effect applied when a skill is used (position change, wait state, combat redirection, etc.)
/// </summary>
public sealed class SkillEffect
{
    public string Type { get; init; } = string.Empty;
    public string? Target { get; init; }
    public string? Effect { get; init; }
    public string? Value { get; init; }
    public string? Description { get; init; }
}

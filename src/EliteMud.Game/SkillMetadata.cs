namespace EliteMud.Game;

/// <summary>
/// Metadata for a skill loaded from an individual file under content/rules/skills/.
/// Contains static skill properties like name, description, class restrictions, and mechanics.
/// </summary>
public sealed record SkillMetadata(
    SkillId Id,
    string Name,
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

    /// <summary>What using it does, for a skill whose file says so; null for one a class of its own handles.</summary>
    public SkillUse? Use { get; init; }

    /// <summary>A field's name as the content wrote it ("Chance"), or as named if it didn't.</summary>
    public string WrittenAs(string field) => FieldNames.GetValueOrDefault(field, field);
}

/// <summary>What using a skill takes and does, as its file says: an attack made of effects, as a spell is.</summary>
/// <param name="Requires">What it takes besides the position, in the order it is asked; without it nothing happens</param>
/// <param name="Checks">What it takes to hit, in the order it is asked; none for a skill that always hits</param>
/// <param name="OnMiss">What happens after the attack for 0 damage that every miss is</param>
/// <param name="Messages">The sets of texts, at least one; one set is drawn for each use</param>
/// <param name="Trigger">When it happens by itself; null when only a body's own trigger or typing uses it</param>
/// <param name="OnYourself">What whoever types it at themselves is told; null for what the attack rules say</param>
public sealed record SkillUse(
    Position MinimumPosition,
    IReadOnlyList<UseRequirement> Requires,
    IReadOnlyList<WrittenCheck> Checks,
    IReadOnlyList<SpellEffect> OnHit,
    IReadOnlyList<SpellEffect> OnMiss,
    IReadOnlyList<SkillTexts> Messages,
    SkillTrigger? Trigger = null,
    string? OnYourself = null);

/// <summary>One of the things that decide whether a skill hits, as its file has it. These are all the kinds there are.</summary>
public abstract record WrittenCheck
{
    private WrittenCheck()
    {
    }

    /// <summary>The roll of the user's skill.</summary>
    /// <param name="Chance">The formula that says whether it passes</param>
    /// <param name="At">Where the formula is in the file, as it is spelled there: "checks[0].chance"</param>
    public sealed record SkillRoll(string Chance, string At) : WrittenCheck;

    /// <summary>The roll against the victim's armor that every blow has.</summary>
    public sealed record ArmorRoll : WrittenCheck;
}

/// <summary>A skill may take the place of a blow for whoever knows it.</summary>
/// <param name="Chance">The formula that says whether it does</param>
/// <param name="At">Where the formula is in the file, as it is spelled there: "trigger.chance"</param>
public sealed record SkillTrigger(string Chance, string At);

/// <summary>What must be so before a skill can be used, of its user or of the victim.</summary>
/// <param name="Message">What the user is told when it isn't</param>
public abstract record UseRequirement(string Message)
{
    /// <summary>Whether what it takes of the user is so; true when it takes nothing of them.</summary>
    public virtual bool MetByUser(ICombatant user) => true;

    /// <summary>Whether what it takes of the victim is so; true when it takes nothing of them.</summary>
    public virtual bool MetByVictim(ICombatant victim) => true;
}

/// <summary>Something must be worn there.</summary>
public sealed record WornRequirement(EquipmentSlot Slot, string Message) : UseRequirement(Message)
{
    public override bool MetByUser(ICombatant user) => user.Equipment.ContainsKey(Slot);
}

/// <summary>The wielded weapon, in one hand or both, must give this type of damage.</summary>
public sealed record WieldedRequirement(DamageType Type, string Message) : UseRequirement(Message)
{
    public override bool MetByUser(ICombatant user) =>
        user.WieldedWeapon()?.Definition.Details?.Weapon?.DamageType == Type;
}

/// <summary>The victim must not be in a fight.</summary>
public sealed record VictimNotFightingRequirement(string Message) : UseRequirement(Message)
{
    public override bool MetByVictim(ICombatant victim) => victim.Fighting is null;
}

/// <summary>What is read of one use of a skill, by what came of it.</summary>
/// <param name="Miss">No lines for a skill without checks that has none</param>
/// <param name="Kill">The same as the hit when the file has none</param>
public sealed record SkillTexts(SeenTexts Hit, SeenTexts Miss, SeenTexts Kill);

/// <summary>The lines each of them reads, as act() templates: $n is the attacker, $N the victim, $p the wielded weapon.</summary>
/// <param name="Room">What everyone else there reads</param>
public sealed record SeenTexts(
    IReadOnlyList<string> Attacker, IReadOnlyList<string> Victim, IReadOnlyList<string> Room);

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

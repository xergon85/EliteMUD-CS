namespace EliteMud.Game;

/// <summary>
/// Metadata for a skill loaded from an individual file under content/rules/skills/.
/// Contains static skill properties like name, description and mechanics.
/// </summary>
/// <param name="Description">What the skill is, for its help text; empty when the file has none</param>
public sealed record SkillMetadata(
    SkillId Id,
    string Name,
    string Description,
    int WaitStateRounds,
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
/// <param name="OnMiss">What a miss does, after the attack for 0 damage if it is one (<paramref name="MissStartsFight"/>)</param>
/// <param name="Messages">The sets of texts, at least one; one set is drawn for each use</param>
/// <param name="Trigger">When it happens by itself; null when only a body's own trigger or typing uses it</param>
/// <param name="OnYourself">What whoever types it at themselves is told; null for what the attack rules say</param>
/// <param name="OnNobody">What whoever types it without anyone to use it on is told; null for a question made of its word</param>
/// <param name="MissStartsFight">Whether a miss is an attack for 0 damage; otherwise it is only told</param>
/// <param name="Target">Whom typing it uses it on</param>
public sealed record SkillUse(
    Position MinimumPosition,
    IReadOnlyList<UseRequirement> Requires,
    IReadOnlyList<WrittenCheck> Checks,
    IReadOnlyList<SpellEffect> OnHit,
    IReadOnlyList<SpellEffect> OnMiss,
    IReadOnlyList<SkillTexts> Messages,
    SkillTrigger? Trigger = null,
    string? OnYourself = null,
    string? OnNobody = null,
    bool MissStartsFight = true,
    SkillTargetType Target = SkillTargetType.SingleEnemy);

/// <summary>Whom typing a skill uses it on, by the names its file has for them.</summary>
public enum SkillTargetType
{
    /// <summary>Whoever is named, or else the one the user fights.</summary>
    SingleEnemy,

    /// <summary>The one the user fights, whatever is typed after the word.</summary>
    Opponent
}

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
/// <param name="Message">What the user is told when it isn't; one about the victim is an act() template, where $N is the victim</param>
public abstract record UseRequirement(string Message)
{
    /// <summary>Whether what it takes of the user is so; true when it takes nothing of them.</summary>
    public virtual bool MetByUser(ICombatant user) => true;

    /// <summary>Whether what it takes of the victim is so; true when it takes nothing of them.</summary>
    /// <param name="wielded">What the user sees the victim wield; null for nothing</param>
    public virtual bool MetByVictim(ICombatant victim, ObjectInstance? wielded) => true;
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
    public override bool MetByVictim(ICombatant victim, ObjectInstance? wielded) => victim.Fighting is null;
}

/// <summary>The user must see the victim wield something, in one hand or both. It needn't be a weapon.</summary>
public sealed record VictimWieldingRequirement(string Message) : UseRequirement(Message)
{
    public override bool MetByVictim(ICombatant victim, ObjectInstance? wielded) => wielded is not null;
}

/// <summary>What is read of one use of a skill, by what came of it.</summary>
/// <param name="Hit">Without a line for the victim when the file has none: then they notice only what the hit leads to</param>
/// <param name="Miss">
/// Without a line for the victim or the room when the file has none for them; no lines at all for a skill without checks
/// that has none
/// </param>
/// <param name="Kill">The same as the hit when the file has none</param>
public sealed record SkillTexts(SeenTexts Hit, SeenTexts Miss, SeenTexts Kill);

/// <summary>
/// The lines each of them reads, as act() templates: $n is the attacker, $N the victim, $p the attacker's wielded weapon
/// and $P the victim's.
/// </summary>
/// <param name="Room">What everyone else there reads</param>
public sealed record SeenTexts(
    IReadOnlyList<string> Attacker, IReadOnlyList<string> Victim, IReadOnlyList<RoomLine> Room);

/// <summary>
/// A line for the others in the room. Any text can be used as one, and is then read by everybody there.
/// </summary>
/// <param name="OnlySeen">Whether it takes sight: whoever can't see the first one it names, $n or $N, doesn't read it</param>
public sealed record RoomLine(string Text, bool OnlySeen = false)
{
    public static implicit operator RoomLine(string text) => new(text);
}

/// <summary>
/// The formulas of a skill that has a class of its own, and a note for builders.
/// </summary>
public sealed class SkillMechanics
{
    public string? HitFormula { get; init; }
    public string? ActivationFormula { get; init; }
    public string? EffectFormula { get; init; }
    public string? Note { get; init; }

    /// <summary>Mechanics field spellings as written, for content diagnostics.</summary>
    public IReadOnlyDictionary<string, string> FieldNames { get; init; } = new Dictionary<string, string>();

    public string WrittenAs(string field) => FieldNames.GetValueOrDefault(field, field);
}

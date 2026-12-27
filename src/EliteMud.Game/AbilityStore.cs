namespace EliteMud.Game;

/// <summary>
/// The skills and spells one character knows, how well, and when each last improved. The rules are the same for both
/// kinds. Legacy: GET_SKILL and SET_SKILL, and improve_skill() in act.other.c:52
/// </summary>
public sealed class AbilityStore
{
    private readonly Dictionary<AbilityId, byte> _proficiencies = new();
    private readonly Dictionary<AbilityId, DateTime> _improvedAt = new();

    public AbilityStore()
    {
        // Wrapped, so that no cast gives a way to write past the checks below
        Proficiencies = _proficiencies.AsReadOnly();
        ImprovedAt = _improvedAt.AsReadOnly();
    }

    /// <summary>Every ability that was ever set, also at 0%, in the order they were first set.</summary>
    public IReadOnlyDictionary<AbilityId, byte> Proficiencies { get; }

    /// <summary>When each ability last improved (UTC), in the order they first did.</summary>
    public IReadOnlyDictionary<AbilityId, DateTime> ImprovedAt { get; }

    /// <summary>
    /// Fills it with what someone knows as they enter the world, a player from the database and a mob from the content.
    /// What it already has stays, unless the same ability is among <paramref name="abilities"/>.
    /// </summary>
    public void Load(IEnumerable<KnownAbility> abilities)
    {
        foreach (var known in abilities)
        {
            SetProficiency(known.Ability, known.Proficiency);
            if (known.ImprovedAt is { } time)
            {
                SetImprovedAt(known.Ability, time);
            }
        }
    }

    /// <summary>How well the character knows it (0-100); 0 if it was never set.</summary>
    public byte GetProficiency(AbilityId ability)
    {
        ability.ThrowIfEmpty();
        return _proficiencies.GetValueOrDefault(ability);
    }

    /// <summary>Sets how well the character knows it; more than 100 becomes 100.</summary>
    public void SetProficiency(AbilityId ability, byte proficiency)
    {
        ability.ThrowIfEmpty();
        _proficiencies[ability] = Math.Min((byte)100, proficiency);
    }

    /// <summary>Sets when it last improved, for a character loaded from a save.</summary>
    public void SetImprovedAt(AbilityId ability, DateTime time)
    {
        ability.ThrowIfEmpty();
        _improvedAt[ability] = time;
    }

    /// <summary>
    /// A chance to get 1% better by using it. True if it improved. Never at 100%, nor within
    /// <see cref="CombatConstants.SkillgainCooldownSeconds"/> of the last time this ability did; otherwise the better
    /// the character knows it, the smaller the chance.
    /// </summary>
    public bool TryImprove(AbilityId ability)
    {
        var proficiency = GetProficiency(ability);
        if (proficiency >= 100)
        {
            return false;
        }

        if (_improvedAt.TryGetValue(ability, out var last)
            && (DateTime.UtcNow - last).TotalSeconds < CombatConstants.SkillgainCooldownSeconds)
        {
            return false;
        }

        // Legacy: if (number(0, 99) > percent) { percent++; SET_SKILL(ch, skill, percent); }
        if (Random.Shared.Next(0, 100) <= proficiency)
        {
            return false;
        }

        SetProficiency(ability, (byte)(proficiency + 1));
        SetImprovedAt(ability, DateTime.UtcNow);
        return true;
    }
}

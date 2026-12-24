namespace EliteMud.Game;

/// <summary>
/// A skill or a spell, for what is the same for both: how well a character knows it and how it improves. Either ID
/// becomes one by itself. Skill 333 and spell 333 are two abilities.
/// </summary>
/// <remarks>
/// Only what really differs between the two asks which it is; <c>AbilityStoreRuleTests</c> lists where.
/// </remarks>
public union AbilityId(SkillId, SpellId) : IEquatable<AbilityId>
{
    /// <summary>
    /// Refuses an ability that is neither (<c>default</c>). Everything that takes an ability to read, set or improve
    /// calls this, so an empty one is a mistake that shows at once, never an unknown ability at 0%.
    /// </summary>
    /// <exception cref="ArgumentException">If it holds no ID</exception>
    public void ThrowIfEmpty()
    {
        if (Value is null)
        {
            throw new ArgumentException("The ability is neither a skill nor a spell.");
        }
    }

    public bool Equals(AbilityId other) => object.Equals(Value, other.Value);

    public override bool Equals(object? obj) => obj is AbilityId other && Equals(other);

    public override int GetHashCode() => Value?.GetHashCode() ?? 0;
}

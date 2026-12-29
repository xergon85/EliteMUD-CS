namespace EliteMud.Application.Skills;

/// <summary>
/// A skill worked out for one use: whether it hits, and what it then does. Nothing has happened, been told or been paid
/// until it is applied, and that happens once.
/// </summary>
/// <param name="apply">Does it, and says what is read of it</param>
public sealed class PreparedUse(Func<IReadOnlyList<SkillMessage>> apply)
{
    private Func<IReadOnlyList<SkillMessage>>? _apply = apply;

    /// <returns>What is read of it</returns>
    /// <exception cref="InvalidOperationException">If it was applied already</exception>
    public IReadOnlyList<SkillMessage> Apply() => (Interlocked.Exchange(ref _apply, null)
        ?? throw new InvalidOperationException("This use was applied already; prepare the skill again for another."))();
}

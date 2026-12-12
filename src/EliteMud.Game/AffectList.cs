namespace EliteMud.Game;

/// <summary>
/// One character's affects and their rules, the same for players and mobs. Legacy: affect_to_char() and
/// affect_remove() in handler.c, affect_update() in spell_parser.c:43
/// </summary>
public sealed class AffectList
{
    private readonly List<Affect> _affects = new();

    public IReadOnlyList<Affect> All => _affects;

    /// <summary>Adds one cast's affects together, replacing any earlier ones of the same types (no stacking).</summary>
    public void Add(IReadOnlyCollection<Affect> affects)
    {
        _affects.RemoveAll(a => affects.Any(added => added.Type == a.Type));
        _affects.AddRange(affects);
    }

    /// <summary>Removes every affect of that type. False if there was none.</summary>
    public bool Remove(AffectType type) => _affects.RemoveAll(a => a.Type == type) > 0;

    /// <summary>
    /// One game hour: counts each affect down while it is 1 or more, and removes it on the tick after it reached 0, so
    /// an affect of 24 hours lasts 25 ticks. Returns the affects that wore off.
    /// </summary>
    public List<Affect> Tick()
    {
        var expired = _affects.Where(HasEnded).ToList();
        _affects.RemoveAll(HasEnded);
        foreach (var affect in _affects)
        {
            affect.DurationHours--;
        }

        return expired;
    }

    private static bool HasEnded(Affect affect) => affect.DurationHours < 1;
}

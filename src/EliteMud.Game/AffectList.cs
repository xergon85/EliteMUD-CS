namespace EliteMud.Game;

/// <summary>
/// One character's affects and their rules, the same for players and mobs. Legacy: affect_to_char() and
/// affect_remove() in handler.c, affect_update() in spell_parser.c:43
/// </summary>
public sealed class AffectList
{
    private readonly List<Affect> _affects = new();

    public IReadOnlyList<Affect> All => _affects;

    /// <summary>Adds an affect, replacing the one of the same source, if any (no stacking).</summary>
    public void Add(Affect affect)
    {
        _affects.RemoveAll(a => a.Source == affect.Source);
        _affects.Add(affect);
    }

    /// <summary>Removes the affect of that source. False if there was none.</summary>
    public bool Remove(AffectSource source) => _affects.RemoveAll(a => a.Source == source) > 0;

    /// <summary>Removes every affect, without any of them wearing off.</summary>
    public void RemoveAll() => _affects.Clear();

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

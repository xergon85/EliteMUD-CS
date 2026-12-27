namespace EliteMud.Game;

/// <summary>
/// A body's part in a fight: its opponent, when it joined, and the passes of the combat round that others have cost it.
/// The same for players and mobs. Legacy: ch->specials.fighting, and the place in combat_list (set_fighting, fight.c:222)
/// </summary>
public sealed class InFight
{
    private static long _joinedSoFar;

    private ICombatant? _opponent;
    private int _passesToLose;

    /// <summary>
    /// Going from nobody to someone joins a fight, another opponent instead of the one it has keeps the place, and nobody
    /// ends it, with the passes that were still to lose.
    /// </summary>
    public ICombatant? Opponent
    {
        get => _opponent;
        set
        {
            if (value is null)
            {
                _passesToLose = 0;
            }
            else if (_opponent is null)
            {
                Joined = Interlocked.Increment(ref _joinedSoFar);
            }

            _opponent = value;
        }
    }

    /// <summary>Higher for whoever joined later; two bodies never have the same. 0 before the first fight.</summary>
    public long Joined { get; private set; }

    /// <summary>Adds passes to lose. Nothing for a body without an opponent.</summary>
    public void LosePasses(int passes)
    {
        if (_opponent is not null)
        {
            _passesToLose += passes;
        }
    }

    /// <summary>Whether this pass is lost. If it is, there is one less to lose.</summary>
    public bool TakeLostPass()
    {
        if (_passesToLose <= 0)
        {
            return false;
        }

        _passesToLose--;
        return true;
    }
}

namespace EliteMud.Game;

/// <summary>
/// How many combat rounds a body still has to wait after what it did or what was done to it. The same count for players
/// and mobs. It never costs a pass of the round (<see cref="InFight"/> counts those). Legacy:
/// ch->char_specials.wait_state
/// </summary>
public sealed class Waiting
{
    public int Rounds { get; set; }

    public bool IsOver => Rounds <= 0;

    /// <summary>Adds to the wait, as legacy WAIT_STATE does (utils.h:396).</summary>
    public void Add(int rounds) => Rounds += rounds;

    public void PassRound()
    {
        if (Rounds > 0)
        {
            Rounds--;
        }
    }
}

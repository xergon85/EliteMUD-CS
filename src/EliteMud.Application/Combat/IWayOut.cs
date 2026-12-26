using EliteMud.Game;

namespace EliteMud.Application.Combat;

/// <summary>How a player who died leaves the game. What that means beyond the world is the server's to know.</summary>
public interface IWayOut
{
    /// <summary>
    /// Takes them out of the world at once, and out of every fight. Call it when they are as they will come back.
    /// </summary>
    void LeaveDead(PlayerState player);
}

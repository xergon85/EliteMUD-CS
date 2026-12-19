namespace EliteMud.Game;

/// <summary>
/// Character sex/gender
/// </summary>
public enum Sex
{
    Neutral = 0,  // Not used for players, only NPCs
    Male = 1,
    Female = 2
}

/// <summary>
/// Character position state
/// Based on legacy POS_* constants
/// </summary>
public enum Position
{
    Dead = 0,
    MortallyWounded = 1,
    Incapacitated = 2,
    Stunned = 3,
    Sleeping = 4,
    Resting = 5,
    Sitting = 6,
    Fighting = 7,
    Standing = 8
    // Note: Legacy also had Swimming(10), Diving(11), Hoovering(12), Flying(13)
    // Not implementing those yet
}

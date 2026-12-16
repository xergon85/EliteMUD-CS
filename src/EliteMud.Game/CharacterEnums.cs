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

/// <summary>
/// Skills enumeration.
/// Based on legacy system - skills use IDs 300-399
/// </summary>
public enum SkillType
{
    // === ACTIVE COMBAT SKILLS ===
    Backstab = 315,   // Legacy: SKILL_BACKSTAB = 315
    Kick = 323,       // Legacy: SKILL_KICK = 323
    Bash = 324,       // Legacy: SKILL_BASH = 324
    Rescue = 325,     // Legacy: SKILL_RESCUE = 325
    
    // === MULTI-ATTACK SKILLS ===
    // Legacy: Used in perform_violence() loop for extra attacks per round
    SecondAttack = 326,   // Legacy: SKILL_2ATTACK = 326, difficulty 120
    ThirdAttack = 327,    // Legacy: SKILL_3ATTACK = 327, difficulty 140
    FourthAttack = 328,   // Legacy: SKILL_4ATTACK = 328, difficulty 160
    DualWield = 329,      // Legacy: SKILL_DUAL = 329, difficulty 160 (requires offhand weapon)
    
    // === PASSIVE DEFENSIVE SKILLS ===
    Dodge = 360,
    Parry = 361,
    Tumble = 362,
    
    // === UTILITY SKILLS ===
    Track = 330,      // Pathfinding skill - shows direction to target
    
    // TODO: Add remaining skills as needed (300-399 range)
}

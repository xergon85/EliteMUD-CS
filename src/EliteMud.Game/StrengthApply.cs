namespace EliteMud.Game;

/// <summary>
/// Legacy str_app (constants.c:2492): what strength adds to hit, to damage and to bashing doors, and how much can be
/// carried with it. Rows 0–25 are strength itself; 26–30 are 18 with an exceptional bonus (18/01–18/50, /51–/75, /76–/90,
/// /91–/99, 18/00). Legacy's wield column isn't used here yet.
/// </summary>
public static class StrengthApply
{
    private static readonly (int ToHit, int ToDamage)[] Table =
    {
        (-5, -4), (-5, -4), (-3, -2), (-3, -1), (-2, -1), (-2, -1), // 0–5
        (-1, 0), (-1, 0), (0, 0), (0, 0), (0, 0), (0, 0), // 6–11
        (0, 0), (0, 0), (0, 0), (0, 0), (0, 1), (1, 1), // 12–17
        (1, 2), (3, 7), (3, 8), (4, 9), (4, 10), (5, 11), // 18–23
        (6, 12), (7, 14), // 24–25
        (1, 3), (2, 3), (2, 4), (2, 5), (3, 6) // 18/01–18/50, /51–/75, /76–/90, /91–/99, 18/00
    };

    private static readonly int[] BashDoorTable =
    {
        0, 1, 2, 3, 4, 5, 6, 6, 8, 8, 10, 10, 12, 12, 14, 14, 16, 18, 20, // 0–18
        50, 55, 60, 65, 70, 75, 80, // 19–25
        25, 30, 35, 40, 45 // 18/01–18/50, /51–/75, /76–/90, /91–/99, 18/00
    };

    private static readonly int[] CarryTable =
    {
        0, 3, 3, 10, 25, 55, 80, 90, 100, 100, 115, 115, 140, 140, 170, 170, 195, 220, 255, // 0–18
        640, 700, 810, 970, 1130, 1440, 1750, // 19–25
        280, 305, 330, 380, 480 // 18/01–18/50, /51–/75, /76–/90, /91–/99, 18/00
    };

    public static int ToHit(int strength, int strengthAdd = 0) => Table[Index(strength, strengthAdd)].ToHit;

    public static int ToDamage(int strength, int strengthAdd = 0) => Table[Index(strength, strengthAdd)].ToDamage;

    /// <summary>In tenths of a percent, on top of the skill (legacy do_bash).</summary>
    public static int BashDoor(int strength, int strengthAdd = 0) => BashDoorTable[Index(strength, strengthAdd)];

    /// <summary>The most that can be carried, in pounds.</summary>
    public static int Carry(int strength, int strengthAdd = 0) => CarryTable[Index(strength, strengthAdd)];

    /// <summary>Legacy STRENGTH_APPLY_INDEX: the bonus only counts at exactly 18 (utils.h:225).</summary>
    private static int Index(int strength, int strengthAdd)
    {
        if (strength != 18 || strengthAdd <= 0)
        {
            return Math.Clamp(strength, 0, 25);
        }

        return strengthAdd switch
        {
            <= 50 => 26,
            <= 75 => 27,
            <= 90 => 28,
            <= 99 => 29,
            _ => 30
        };
    }
}

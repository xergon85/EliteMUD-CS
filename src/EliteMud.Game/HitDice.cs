namespace EliteMud.Game;

/// <summary>
/// The dice a mob's hit points are rolled with, read as any <see cref="Dice"/>: "60d10+10", or a plain number, "5000",
/// for a mob that always has the same. What they are alone about is that a roll is at least 1.
/// </summary>
public sealed record HitDice(int Count, int Sides, int Bonus)
{
    /// <summary>A plain number is a valid hit dice: it always comes to that.</summary>
    public static implicit operator HitDice(int hitPoints) => new(0, 0, hitPoints);

    /// <summary>What it comes to when every die shows 1.</summary>
    public long Lowest => new Dice(Count, Sides, Bonus).Lowest;

    /// <summary>What it comes to when every die shows its most.</summary>
    public long Highest => new Dice(Count, Sides, Bonus).Highest;

    /// <summary>The hit dice written, or null when the text isn't any.</summary>
    public static HitDice? Parse(string text) =>
        Dice.Parse(text) is var (count, sides, bonus) ? new HitDice(count, sides, bonus) : null;

    /// <summary>One roll, at least 1: nobody comes into the world dead.</summary>
    public int Roll(Random random)
    {
        var hitPoints = Bonus;
        if (Sides > 0)
        {
            for (var die = 0; die < Count; die++)
            {
                hitPoints += random.Next(1, Sides + 1);
            }
        }

        return Math.Max(1, hitPoints);
    }
}

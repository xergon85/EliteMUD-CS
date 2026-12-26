using System.Globalization;
using System.Text.RegularExpressions;

namespace EliteMud.Game;

/// <summary>
/// The dice a mob's hit points are rolled with, and the one place they are read from text: "60d10+10", "2d6",
/// "3d8-4", or a plain number, "5000", for a mob that always has the same. Dice with no sides, as legacy's "1d0+1500",
/// add nothing.
/// </summary>
public sealed partial record HitDice(int Count, int Sides, int Bonus)
{
    // A mob has a short of hit points, so more dice than this could only waste time
    private const int MostDice = short.MaxValue;

    /// <summary>A plain number is a valid hit dice: it always comes to that.</summary>
    public static implicit operator HitDice(int hitPoints) => new(0, 0, hitPoints);

    /// <summary>What it comes to when every die shows 1.</summary>
    public long Lowest => (Sides > 0 ? Count : 0) + (long)Bonus;

    /// <summary>What it comes to when every die shows its most.</summary>
    public long Highest => (long)Count * Sides + Bonus;

    /// <summary>The hit dice written, or null when the text isn't any.</summary>
    public static HitDice? Parse(string text)
    {
        var match = Written().Match(text);
        if (!match.Success
            || !TryNumber(match.Groups["count"], out var count)
            || !TryNumber(match.Groups["sides"], out var sides)
            || !TryNumber(match.Groups["bonus"], out var bonus))
        {
            return null;
        }

        var dice = new HitDice(count, sides, bonus);
        return count <= MostDice && sides < int.MaxValue && dice.Highest <= int.MaxValue ? dice : null;
    }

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

    /// <summary>A part that isn't written, such as the bonus of "2d6", is 0.</summary>
    private static bool TryNumber(Group part, out int number)
    {
        number = 0;
        return !part.Success
               || int.TryParse(part.ValueSpan, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);
    }

    [GeneratedRegex(@"\A(?:(?<count>[0-9]+)d(?<sides>[0-9]+)(?<bonus>[+-][0-9]+)?|(?<bonus>[0-9]+))\z")]
    private static partial Regex Written();
}

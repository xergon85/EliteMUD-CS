using System.Globalization;
using System.Text.RegularExpressions;

namespace EliteMud.Game;

/// <summary>
/// Dice and what is added to them, and the one place they are read from text: "60d10+10", "2d6", "3d8-4", or a plain
/// number, "5000", for the same every time. Dice with no sides, as legacy's "1d0+1500", add nothing.
/// </summary>
public sealed partial record Dice(int Count, int Sides, int Bonus)
{
    // A mob has a short of hit points, so more dice than this could only waste time
    private const int MostDice = short.MaxValue;

    /// <summary>What it comes to when every die shows 1.</summary>
    public long Lowest => (Sides > 0 ? Count : 0) + (long)Bonus;

    /// <summary>What it comes to when every die shows its most.</summary>
    public long Highest => (long)Count * Sides + Bonus;

    /// <summary>The dice written, or null when the text isn't any.</summary>
    public static Dice? Parse(string text)
    {
        var match = Written().Match(text);
        if (!match.Success
            || !TryNumber(match.Groups["count"], out var count)
            || !TryNumber(match.Groups["sides"], out var sides)
            || !TryNumber(match.Groups["bonus"], out var bonus))
        {
            return null;
        }

        var dice = new Dice(count, sides, bonus);
        return count <= MostDice && sides < int.MaxValue && dice.Highest <= int.MaxValue ? dice : null;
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

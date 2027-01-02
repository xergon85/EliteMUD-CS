namespace EliteMud.Game;

/// <summary>
/// The gold coins someone has: never less than 0, and at most what a number can hold. Only these methods change how many.
/// </summary>
/// <param name="coins">What it starts with; less than 0 is none</param>
public sealed class Purse(int coins)
{
    public int Coins { get; private set; } = Math.Max(coins, 0);

    /// <summary>Whether there is no room for even one more.</summary>
    public bool IsFull => Coins == int.MaxValue;

    /// <summary>Adds as many of the coins as there is room for.</summary>
    /// <param name="coins">0 or more</param>
    /// <returns>How many were added</returns>
    public int Add(int coins)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(coins);
        var added = Math.Min(coins, int.MaxValue - Coins);
        Coins += added;
        return added;
    }

    /// <summary>Takes all of the coins, or none and answers false if there aren't that many.</summary>
    /// <param name="coins">0 or more, and it may be more than any purse can hold</param>
    public bool TryTake(long coins)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(coins);
        if (coins > Coins)
        {
            return false;
        }

        Coins -= (int)coins;
        return true;
    }

    /// <summary>Takes every coin.</summary>
    /// <returns>How many there were</returns>
    public int Empty()
    {
        var all = Coins;
        Coins = 0;
        return all;
    }
}

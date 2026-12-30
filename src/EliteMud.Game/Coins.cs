namespace EliteMud.Game;

/// <summary>
/// What a pile of gold coins is: how it looks from its amount, and how many there are in a thing. Legacy: create_money
/// (handler.c:1670).
/// </summary>
public static class Coins
{
    private const string Money = "money";

    /// <summary>
    /// A pile that shows about how many there are, and never the number. The guess for whoever looks closer is made here,
    /// once.
    /// </summary>
    /// <param name="amount">At least 1</param>
    /// <param name="random">What rolls the guess for a pile of thousands</param>
    public static ObjectDefinition Pile(int amount, Random random)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(amount, 1);
        var pile = amount switch
        {
            1 => "a gold coin",
            <= 100 => "a small pile of gold coins",
            <= 1_000 => "a pile of gold coins",
            <= 25_000 => "a large heap of gold coins",
            <= 500_000 => "a huge mound of gold coins",
            _ => "an enormous mountain of gold coins"
        };
        return new ObjectDefinition(
            Id: -2, // Not from the content files
            Name: amount == 1 ? "coin gold" : "coins gold",
            ShortDescription: pile,
            LongDescription: amount == 1
                ? "One miserable gold coin is lying here."
                : $"{TextCleaner.Capitalize(pile)} is lying here.",
            Description: Guess(amount, random),
            Type: Money,
            WearSlots: ["take"],
            Flags: [],
            Details: null,
            Values: [amount, 0, 0, 0],
            Weight: 0,
            Cost: amount,
            Modifiers: []);
    }

    /// <summary>How many coins the thing is, or null when it is no money, or money without an amount.</summary>
    public static int? In(ObjectInstance thing)
    {
        var what = thing.Definition;
        if (!what.Type.Equals(Money, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var amount = what.Details?.Money?.Amount ?? what.Values.FirstOrDefault();
        return amount > 0 ? amount : null;
    }

    /// <summary>The exact number in words, such as "55 gold coins".</summary>
    public static string Counted(int amount) => amount == 1 ? "1 gold coin" : $"{amount} gold coins";

    private static string Guess(int amount, Random random)
    {
        var thousands = amount / 1_000;
        return amount switch
        {
            1 => "It's just one miserable little gold coin.",
            < 10 => $"There are {amount} coins.",
            < 100 => $"There are about {amount / 10 * 10} coins.",
            < 1_000 => $"It looks to be about {amount / 100 * 100} coins.",
            < 100_000 => $"You guess there are, maybe, {random.Next(thousands, 2 * thousands + 1) * 1_000} coins.",
            _ => "There are a LOT of coins."
        };
    }
}

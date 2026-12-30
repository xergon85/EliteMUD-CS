using EliteMud.Game;
using EliteMud.Tests.Ai;

namespace EliteMud.Tests.Game;

/// <summary>What a pile of coins is (docs/intents/74-mobs-carry-gold.md): each row of its tables, at both ends.</summary>
public sealed class CoinsTests
{
    [Theory]
    [InlineData(1, "a gold coin", "One miserable gold coin is lying here.")]
    [InlineData(2, "a small pile of gold coins", "A small pile of gold coins is lying here.")]
    [InlineData(100, "a small pile of gold coins", "A small pile of gold coins is lying here.")]
    [InlineData(101, "a pile of gold coins", "A pile of gold coins is lying here.")]
    [InlineData(1_000, "a pile of gold coins", "A pile of gold coins is lying here.")]
    [InlineData(1_001, "a large heap of gold coins", "A large heap of gold coins is lying here.")]
    [InlineData(25_000, "a large heap of gold coins", "A large heap of gold coins is lying here.")]
    [InlineData(25_001, "a huge mound of gold coins", "A huge mound of gold coins is lying here.")]
    [InlineData(500_000, "a huge mound of gold coins", "A huge mound of gold coins is lying here.")]
    [InlineData(500_001, "an enormous mountain of gold coins", "An enormous mountain of gold coins is lying here.")]
    [InlineData(int.MaxValue, "an enormous mountain of gold coins", "An enormous mountain of gold coins is lying here.")]
    public void APile_LooksLikeItsAmount_AndHoldsAllOfIt(int amount, string inACorpse, string onTheFloor)
    {
        var pile = Coins.Pile(amount, new FixedRandom(0));

        Assert.Equal((inACorpse, onTheFloor), (pile.ShortDescription, pile.LongDescription));
        Assert.Equal(0, pile.Weight);
        Assert.Equal(amount == 1 ? "coin gold" : "coins gold", pile.Name);
        Assert.Equal(amount, Coins.In(new ObjectInstance(1, pile)));
    }

    /// <summary>With the lowest roll and with the highest: only thousands are rolled.</summary>
    [Theory]
    [InlineData(1, "It's just one miserable little gold coin.")]
    [InlineData(2, "There are 2 coins.")]
    [InlineData(9, "There are 9 coins.")]
    [InlineData(10, "There are about 10 coins.")]
    [InlineData(99, "There are about 90 coins.")]
    [InlineData(100, "It looks to be about 100 coins.")]
    [InlineData(999, "It looks to be about 900 coins.")]
    [InlineData(1_000, "You guess there are, maybe, 1000 coins.", "You guess there are, maybe, 2000 coins.")]
    [InlineData(99_999, "You guess there are, maybe, 99000 coins.", "You guess there are, maybe, 198000 coins.")]
    [InlineData(100_000, "There are a LOT of coins.")]
    [InlineData(int.MaxValue, "There are a LOT of coins.")]
    public void LookingCloser_GuessesHowMany(int amount, string lowest, string? highest = null)
    {
        Assert.Equal(lowest, Coins.Pile(amount, new FixedRandom(0)).Description);
        Assert.Equal(highest ?? lowest, Coins.Pile(amount, new FixedRandom(int.MaxValue)).Description);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void NoCoins_AreNoPile(int amount) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Coins.Pile(amount, new FixedRandom(0)));

    [Theory]
    [InlineData("Money", 250, 0, 250)]
    [InlineData("money", null, 250, 250)]
    [InlineData("Money", 0, 0, null)]
    [InlineData("Money", null, null, null)]
    [InlineData("Money", -5, -5, null)]
    [InlineData("Treasure", 250, 250, null)]
    public void WhatIsMoneyWithAnAmount_IsCoins(string type, int? inDetails, int? inValues, int? expected)
    {
        var thing = new ObjectInstance(1, new ObjectDefinition(
            1, "pouch", "a pouch", "A pouch is here.", "Desc", type, ["Take"], [],
            inDetails is { } amount ? new ObjectDetails { Money = new ObjectMoney(amount) } : null,
            inValues is { } value ? [value] : [], 1, 10, []));

        Assert.Equal(expected, Coins.In(thing));
    }

    [Fact]
    public void OneCoin_IsCountedAsOne()
    {
        Assert.Equal("1 gold coin", Coins.Counted(1));
        Assert.Equal("55 gold coins", Coins.Counted(55));
    }
}

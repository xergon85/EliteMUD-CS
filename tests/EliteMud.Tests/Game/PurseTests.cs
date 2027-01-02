using EliteMud.Game;

namespace EliteMud.Tests.Game;

/// <summary>How many coins someone has (docs/intents/76-everyone-has-a-purse.md).</summary>
public sealed class PurseTests
{
    [Theory]
    [InlineData(55, 55)]
    [InlineData(0, 0)]
    [InlineData(-5, 0)]
    [InlineData(int.MinValue, 0)]
    public void ItStartsWithWhatItIsGiven_AndNeverWithLessThanNothing(int given, int coins) =>
        Assert.Equal(coins, new Purse(given).Coins);

    [Theory]
    [InlineData(0, 55, 55)]
    [InlineData(int.MaxValue - 55, 55, 55)]
    [InlineData(int.MaxValue - 10, 55, 10)]
    [InlineData(int.MaxValue, 55, 0)]
    [InlineData(1, int.MaxValue, int.MaxValue - 1)]
    public void Add_TakesWhatThereIsRoomFor(int before, int coins, int added)
    {
        var purse = new Purse(before);

        Assert.Equal(added, purse.Add(coins));

        Assert.Equal(before + added, purse.Coins);
        Assert.Equal(purse.Coins == int.MaxValue, purse.IsFull);
    }

    [Theory]
    [InlineData(55, 20, 35)]
    [InlineData(55, 55, 0)]
    [InlineData(55, 0, 55)]
    [InlineData(int.MaxValue, int.MaxValue, 0)]
    public void TryTake_TakesThemAll(int before, long coins, int left)
    {
        var purse = new Purse(before);

        Assert.True(purse.TryTake(coins));

        Assert.Equal(left, purse.Coins);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(55, 56)]
    [InlineData(int.MaxValue, int.MaxValue + 1L)]
    [InlineData(int.MaxValue, long.MaxValue)]
    public void TryTake_TakesNothing_WhenThereArentThatMany(int before, long coins)
    {
        var purse = new Purse(before);

        Assert.False(purse.TryTake(coins));

        Assert.Equal(before, purse.Coins);
    }

    [Fact]
    public void Empty_GivesThemAll_Once()
    {
        var purse = new Purse(55);

        Assert.Equal(55, purse.Empty());
        Assert.Equal(0, purse.Empty());
        Assert.Equal(0, purse.Coins);
    }

    [Fact]
    public void ANegativeNumber_IsAMistakeOfTheCaller_AndChangesNothing()
    {
        var purse = new Purse(55);

        Assert.Throws<ArgumentOutOfRangeException>(() => purse.Add(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => purse.TryTake(-1));
        Assert.Equal(55, purse.Coins);
    }
}

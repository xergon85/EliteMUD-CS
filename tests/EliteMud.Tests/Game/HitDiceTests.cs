using EliteMud.Game;
using EliteMud.Tests.Ai;

namespace EliteMud.Tests.Game;

/// <summary>How a mob's hit dice are read and rolled (docs/intents/52-mob-by-level.md).</summary>
public class HitDiceTests
{
    [Theory]
    [InlineData("60d10+10", 60, 10, 10, 70, 610)]
    [InlineData("2d6", 2, 6, 0, 2, 12)]
    [InlineData("3d8-1", 3, 8, -1, 2, 23)]
    [InlineData("5000", 0, 0, 5000, 5000, 5000)]
    [InlineData("0d0+300", 0, 0, 300, 300, 300)] // legacy's files have both of these
    [InlineData("1d0+1500", 1, 0, 1500, 1500, 1500)]
    public void ReadsDiceAndPlainNumbers(string text, int count, int sides, int bonus, long lowest, long highest)
    {
        var dice = HitDice.Parse(text);

        Assert.Equal(new HitDice(count, sides, bonus), dice);
        Assert.Equal((lowest, highest), (dice!.Lowest, dice.Highest));
        Assert.Equal(lowest, dice.Roll(new FixedRandom(1)));
        Assert.Equal(highest, dice.Roll(new FixedRandom(int.MaxValue)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("d10")]
    [InlineData("60x10")]
    [InlineData("60d")]
    [InlineData("60d10+")]
    [InlineData("60d10+10 ")]
    [InlineData("60d10+10\n")]
    [InlineData("60 d10")]
    [InlineData("-60d10")]
    [InlineData("-5")]
    [InlineData("2d6+1d4")]
    [InlineData("٣d6")]
    [InlineData("99999999999")]
    [InlineData("1d2147483647")]
    [InlineData("30000d2000000")] // more than an int when they all show their most
    [InlineData("2000000000d1")] // would take seconds to roll
    public void AnythingElse_IsNotHitDice(string text) => Assert.Null(HitDice.Parse(text));

    [Fact]
    public void ARoll_IsAtLeastOne() =>
        Assert.Equal(1, HitDice.Parse("3d8-4")!.Roll(new FixedRandom(1))); // 3 - 4

    [Fact]
    public void APlainNumber_IsHitDice()
    {
        HitDice dice = 41;

        Assert.Equal(41, dice.Roll(new Random(1)));
        Assert.Equal(HitDice.Parse("41"), dice);
    }
}

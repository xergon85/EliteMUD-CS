using EliteMud.Scripting;

namespace EliteMud.Tests.Scripting;

/// <summary>
/// The limits a number is checked against before it is made whole: the number itself must be within an int, at both
/// ends, so a fraction past the last one is beyond it though dropping the fraction would bring it back.
/// </summary>
public sealed class WholeNumberTests
{
    [Theory]
    [InlineData(2147483647.0, true)]
    [InlineData(2147483646.5, true)]
    [InlineData(2147483647.5, false)]
    [InlineData(2147483648.0, false)]
    [InlineData(-2147483648.0, true)]
    [InlineData(-2147483647.5, true)]
    [InlineData(-2147483648.5, false)]
    [InlineData(-2147483649.0, false)]
    public void ANumber_IsWithinAnInt_BeforeItIsMadeWhole(double number, bool within)
    {
        Assert.Equal(within ? null : "beyond the whole numbers the game can count", new WholeNumber().Refuses(number));
    }
}

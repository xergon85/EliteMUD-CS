using EliteMud.Application.Commands.Shared;

namespace EliteMud.Tests.Commands;

public class TargetParserTests
{
    [Fact]
    public void ParseTarget_WithSimpleName_ReturnsIndex1()
    {
        // Arrange
        var input = "corpse";

        // Act
        var (index, name) = TargetParser.ParseTarget(input);

        // Assert
        Assert.Equal(1, index);
        Assert.Equal("corpse", name);
    }

    [Fact]
    public void ParseTarget_WithIndexedName_ReturnsCorrectIndexAndName()
    {
        // Arrange
        var input = "2.corpse";

        // Act
        var (index, name) = TargetParser.ParseTarget(input);

        // Assert
        Assert.Equal(2, index);
        Assert.Equal("corpse", name);
    }

    [Fact]
    public void ParseTarget_WithAllPrefix_ReturnsNegativeOne()
    {
        // Arrange
        var input = "all.corpse";

        // Act
        var (index, name) = TargetParser.ParseTarget(input);

        // Assert
        Assert.Equal(-1, index);
        Assert.Equal("corpse", name);
    }

    [Fact]
    public void ParseTarget_WithInvalidNumber_ReturnsZero()
    {
        // Arrange
        var input = "abc.corpse";

        // Act
        var (index, name) = TargetParser.ParseTarget(input);

        // Assert
        Assert.Equal(0, index);
        Assert.Equal("abc.corpse", name);
    }

    [Theory]
    [InlineData("2147483648.corpse")]
    [InlineData("\u0663.corpse")] // an Arabic three: a digit, but not a number int can parse
    public void ParseTarget_WithANumberThatDoesNotFit_ReturnsZero(string input)
    {
        Assert.Equal((0, input), TargetParser.ParseTarget(input));
    }

    [Fact]
    public void ParseTarget_WithNoDot_ReturnsIndex1()
    {
        // Arrange
        var input = "sword";

        // Act
        var (index, name) = TargetParser.ParseTarget(input);

        // Assert
        Assert.Equal(1, index);
        Assert.Equal("sword", name);
    }

    [Fact]
    public void ParseTarget_WithEmptyString_ReturnsIndex1()
    {
        // Arrange
        var input = "";

        // Act
        var (index, name) = TargetParser.ParseTarget(input);

        // Assert
        Assert.Equal(1, index);
        Assert.Equal("", name);
    }

    [Fact]
    public void ParseTarget_WithLargeIndex_ParsesCorrectly()
    {
        // Arrange
        var input = "99.corpse";

        // Act
        var (index, name) = TargetParser.ParseTarget(input);

        // Assert
        Assert.Equal(99, index);
        Assert.Equal("corpse", name);
    }
}

using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Game;

/// <summary>
/// Legacy descriptions are hand-wrapped, so their line breaks are kept and sent as telnet line endings.
/// </summary>
public class TextCleanerTests
{
    [Fact]
    public void CleanMultiline_KeepsLegacyLineBreaks()
    {
        var text = "You are in a small room\r\nwith wooden desks.  \n\tA door leads east.\n\n";

        Assert.Equal("You are in a small room\nwith wooden desks.\n A door leads east.", TextCleaner.CleanMultiline(text));
    }

    [Fact]
    public void CleanMultiline_TurnsEscapedNewlinesIntoLineBreaks()
    {
        Assert.Equal("first\nsecond", TextCleaner.CleanMultiline("first\\nsecond"));
    }

    [Fact]
    public void Clean_StillFlattensSingleLineFields()
    {
        Assert.Equal("a small rat", TextCleaner.Clean("a small\nrat"));
    }

    [Theory]
    [InlineData("The halfling", "the halfling")]
    [InlineData("A demon statue", "a demon statue")]
    [InlineData("An orc", "an orc")]
    [InlineData("THE guard", "tHE guard")] // only the first letter, as in legacy
    [InlineData("\nThe halfling\n", "the halfling")]
    [InlineData("the halfling", "the halfling")]
    [InlineData("Theodore", "Theodore")]
    [InlineData("Asmodeus", "Asmodeus")]
    [InlineData("Another guard", "Another guard")]
    [InlineData("Sir A The Knight", "Sir A The Knight")]
    [InlineData("Thor", "Thor")]
    [InlineData("#YThe yellow bird#N", "#YThe yellow bird#N")]
    [InlineData("", "")]
    public void ShortDescription_BeginsWithASmallArticle_AndIsElseAsWritten(string written, string expected)
    {
        var mob = new MobDefinition(
            100, "thing", written, "Long", "Desc", 1, "Human", "None", new List<string>(),
            new StatBlock(10, 10, 10, 10, 10, 10), new List<string>(), 10, 10, 0, new List<MobAttack>(), null);
        var item = new ObjectDefinition(100, "thing", written, "Long", "Desc", "Other", [], [], null, [], 1, 10, []);

        Assert.Equal(expected, mob.ShortDescription);
        Assert.Equal(expected, item.ShortDescription);
    }

    /// <summary>The files say "The halfling" and "A demon statue".</summary>
    [Fact]
    public void TheZoneFilesCapitalArticles_AreSmallInTheGame()
    {
        Assert.Equal("the halfling", RealWorld.State.MobDefinitions[544].ShortDescription);
        Assert.DoesNotContain(
            RealWorld.State.MobDefinitions.Values.Select(mob => mob.ShortDescription), BeginsWithACapitalArticle);
        Assert.DoesNotContain(
            RealWorld.State.ObjectDefinitions.Values.Select(item => item.ShortDescription), BeginsWithACapitalArticle);

        static bool BeginsWithACapitalArticle(string text) => text.Split(' ')[0] is "A" or "An" or "The";
    }

    [Theory]
    [InlineData("the halfling is using:", "The halfling is using:")]
    [InlineData("Thor is using:", "Thor is using:")]
    [InlineData("#Yan orc#N is using:", "#YAn orc#N is using:")]
    [InlineData("#:b#wa rat bites you.#N", "#:b#wA rat bites you.#N")]
    [InlineData("#xa rat", "#xa rat")] // no color, so "#" is the first character
    [InlineData("##ra rat", "##ra rat")] // a written "#"
    [InlineData("#R", "#R")]
    [InlineData("#", "#")]
    [InlineData("", "")]
    public void Capitalize_TouchesOnlyTheFirstLetter_AfterTheColorCodes(string line, string expected)
    {
        Assert.Equal(expected, TextCleaner.Capitalize(line));
    }

    /// <summary>What the translator turns into a color is passed over, and nothing else is.</summary>
    [Fact]
    public void Capitalize_KnowsTheSameColorsAsTheTranslator()
    {
        foreach (var code in Enumerable.Range(' ', '~' - ' ' + 1).Select(code => (char)code))
        {
            foreach (var written in new[] { $"#{code}", $"#:{code}" })
            {
                var isColor = ColorTranslator.TranslateColors(written).StartsWith('\x1B');

                Assert.Equal(isColor ? $"{written}Ab" : $"{written}ab", TextCleaner.Capitalize($"{written}ab"));
            }
        }
    }

    [Fact]
    public void RoomDescription_KeepsItsLines()
    {
        var room = new RoomDefinition(1, "Temple", "line one\nline two", new List<ExitDefinition>());

        Assert.Equal("line one\nline two", room.Description);
    }

    [Fact]
    public void TempleOfMidgaard_KeepsItsLegacyLines()
    {
        var lines = RealWorld.State.World.GetRoom(3001).Description.Split('\n');

        Assert.True(lines.Length > 1);
        Assert.All(lines, line => Assert.True(line.Length <= 80, $"line longer than 80: {line}"));
    }

    [Theory]
    [InlineData("one\ntwo", "one\r\ntwo")]
    [InlineData("one\r\ntwo", "one\r\ntwo")]
    [InlineData("no breaks", "no breaks")]
    public void Telnet_SendsCrLfLineEndings(string message, string expected)
    {
        Assert.Equal(expected, TelnetSession.ToTelnetLineEndings(message));
    }
}

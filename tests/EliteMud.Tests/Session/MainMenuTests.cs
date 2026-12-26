using System.Text.RegularExpressions;
using EliteMud.Application.Session;
using EliteMud.Server;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Session;

/// <summary>How the main menu looks. What its choices do, over sockets, is in <see cref="OneSessionTests"/>.</summary>
public sealed class MainMenuTests
{
    private static readonly string Menu = new PromptCatalog(
        RulesContentLoader.Load(Path.Combine(RealWorld.RepositoryRoot, "content")).Rules).GetMainMenu();

    [Fact]
    public void TheMenu_IsAllAscii_AndEveryCodeIsAColor()
    {
        Assert.All(Menu, character => Assert.True(char.IsAscii(character), $"'{character}' can't be sent"));
        Assert.DoesNotContain("#", ColorTranslator.TranslateColors(Menu));
    }

    [Fact]
    public void TheChoices_AreOneFlag_AllRowsAsWide()
    {
        var rows = Menu.Split('\n').Where(row => row.Contains("#:")).Select(Visible).ToList();

        Assert.Equal(["(0)", "(1)", "(2)", "(3)", "(p)", "(c)"], rows.Select(row => row.Trim()[..3]));
        Assert.Single(rows.Select(row => row.Length).Distinct());
        Assert.Contains("(c) Choose another character.", rows[5]);
    }

    [Fact]
    public void TheFirstRow_IsBlueWithAYellowColumn()
    {
        var row = Menu.Split('\n').Single(row => row.Contains("(0)"));

        Assert.Equal(
            "\x1B[1;44m\x1B[1;31m(0) Quit El\x1B[1;43mit\x1B[1;44meMud.                     \x1B[0;37m",
            ColorTranslator.TranslateColors(row).Trim(' ', '\r'));
    }

    private static string Visible(string row) => Regex.Replace(row.TrimEnd('\r'), "#:?[A-Za-z]", "");
}

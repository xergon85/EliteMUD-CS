using EliteMud.Application.Characters;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Tests.Game;

/// <summary>A sex knows its words, and a text has them for a player and a mob alike (docs/intents/64-sex-is-a-type.md).</summary>
public sealed class SexTests
{
    private const string Text = "Seen: $e, $m, $s; $E, $M, $S.";

    private static readonly PlayerState Viewer = new(1, "Viewer", 1);

    private readonly ActMessageService _act = new();

    [Theory]
    [InlineData("Male")]
    [InlineData("Female")]
    [InlineData("Neutral")]
    public void ASex_IsFoundByItsName_InUpperOrLowerCase(string name)
    {
        var sex = Assert.Single(Sex.All, known => known.Name == name);

        Assert.Same(sex, Sex.Find(name));
        Assert.Same(sex, Sex.Find(name.ToUpperInvariant()));
        Assert.Same(sex, Sex.Find(name.ToLowerInvariant()));
        Assert.Equal(name, sex.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("1")]
    [InlineData("Mael")]
    [InlineData(" Male")]
    public void WhatIsNoSex_IsNotFound(string name) => Assert.Null(Sex.Find(name));

    [Theory]
    [InlineData("Male", "he, him, his")]
    [InlineData("Female", "she, her, her")]
    [InlineData("Neutral", "it, it, its")]
    public void AText_HasTheWords_ForAPlayerAndAMob(string name, string words)
    {
        var sex = Sex.Find(name)!;
        var player = new PlayerState(2, "Someone", 1, sex: sex);
        var mob = Mob(sex);

        Assert.Equal($"Seen: {words}; {words}.\r\n", _act.FormatMessage(Text, EyesOf(Viewer), player, mob));
        Assert.Equal($"Seen: {words}; {words}.\r\n", _act.FormatMessage(Text, EyesOf(Viewer), mob, player));
    }

    [Theory]
    [InlineData("Male")]
    [InlineData("Female")]
    [InlineData("Neutral")]
    public void WhoeverReadsAboutThemselves_IsYou(string name)
    {
        var reader = new PlayerState(2, "Reader", 1, sex: Sex.Find(name));

        Assert.Equal(
            "Seen: you, you, your; you, you, your.\r\n", _act.FormatMessage(Text, EyesOf(reader), reader, reader));
    }

    private static Eyes EyesOf(PlayerState reader) => Sight.Standard.Of(reader);

    [Fact]
    public void WhateverHasNoSex_IsNeutral()
    {
        Assert.Same(Sex.Neutral, Viewer.Sex);
        Assert.Same(Sex.Neutral, Mob(null).Sex);
        Assert.Equal(
            "Seen: it, it, its; it, it, its.\r\n",
            _act.FormatMessage(Text, EyesOf(Viewer), new object(), new object()));
    }

    /// <param name="sex">Left out of the definition when null</param>
    private static MobInstance Mob(Sex? sex)
    {
        var definition = new MobDefinition(
            100, "halfling", "the halfling", "A halfling is here.", "Desc", 5, "Human", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 10, 0, new List<MobAttack>(), null);
        return new MobInstance(1, sex is null ? definition : definition with { Sex = sex });
    }
}

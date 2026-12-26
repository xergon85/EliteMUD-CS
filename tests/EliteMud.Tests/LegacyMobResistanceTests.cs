using EliteMud.Legacy.Import;

namespace EliteMud.Tests;

/// <summary>
/// A mob's two kinds of resistance, as legacy load_mobiles reads them (db.c): the five saves, which only an R line
/// changes (db.c:1688), and the list per spell, skill or weapon type (db.c:1644).
/// </summary>
public sealed class LegacyMobResistanceTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"elitemud-resist-{Guid.NewGuid():N}");
    private readonly LegacyImportLog _log = new();

    public LegacyMobResistanceTests()
    {
        Directory.CreateDirectory(_folder);
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void AnRLine_SetsTheSavesItGives_AndMinusOneKeepsTheDefault()
    {
        var mob = Single(SimpleMob(12025, rLine: "-1 -1 -1 -1 50"));

        Assert.Equal(new MobSavesContent(MagicResistance: 50), mob.Saves);
        Assert.Null(mob.Resists);
        Assert.Empty(_log.Messages);
    }

    [Fact]
    public void AnRLine_OfZeros_SetsZeros()
    {
        var mob = Single(SimpleMob(12025, rLine: "0 0 0 0 10"));

        Assert.Equal(new MobSavesContent(0, 0, 0, 0, 10), mob.Saves);
    }

    [Fact]
    public void AnRLine_ValueOver100_Is100_AndLogged()
    {
        var mob = Single(SimpleMob(12025, rLine: "-1 -1 -1 150 5"));

        Assert.Equal(new MobSavesContent(Poison: 100, MagicResistance: 5), mob.Saves);
        var message = Assert.Single(_log.Messages);
        Assert.Equal("mob/test.mob #12025", message.Source);
        Assert.Contains("150", message.Text);
    }

    [Fact]
    public void AnRLine_WithFewerThanFiveNumbers_KeepsWhatItHas_AndIsLogged()
    {
        var mob = Single(SimpleMob(12025, rLine: "-1 -1 30") + SimpleMob(12026));

        Assert.Equal(new MobSavesContent(Magic: 30), mob.Saves);
        var message = Assert.Single(_log.Messages, message => message.Severity == LegacyImportSeverity.Warning);
        Assert.Equal("mob/test.mob #12025", message.Source);
        Assert.Contains("3 of 5", message.Text);
    }

    [Fact]
    public void AnOldFormatMob_DropsItsFiveValues_AsLegacyDoes_AndLogsIt()
    {
        var mob = Single(OldFormatMob(2, resistances: "1 2 3 4 5"));

        Assert.Null(mob.Saves);
        var message = Assert.Single(_log.Messages);
        Assert.Equal("mob/test.mob #2", message.Source);
        Assert.Contains("1 2 3 4 5", message.Text);
    }

    [Fact]
    public void AnOldFormatMob_WithAnRLine_GetsTheRLine()
    {
        var mob = Single(OldFormatMob(2, resistances: "1 2 3 4 5") + "R\n-1 -1 -1 -1 40\n");

        Assert.Equal(new MobSavesContent(MagicResistance: 40), mob.Saves);
    }

    [Fact]
    public void DiceGluedToTheEndOfTheAttacks_KeepsItsPlace()
    {
        var mobs = Load(SimpleMob(12077, attacks: "400 500 100 3d6+9-1") + SimpleMob(12078));

        Assert.Equal(new[] { 12077, 12078 }, mobs.Select(mob => mob.Id));
        var general = mobs[0];
        Assert.Equal("3d6+9", Assert.Single(general.Attacks!).DamageDice);
        Assert.Null(general.Saves);
        Assert.Null(general.Resists);
        Assert.Equal(425, mobs[1].Gold);
        Assert.Empty(_log.Messages);
    }

    [Fact]
    public void TheList_IsNamed_AndApartFromTheSaves()
    {
        var mob = Single(SimpleMob(5000, resists: "7 100 38 100 40 100 -1"));

        Assert.Null(mob.Saves);
        Assert.Equal(
            new[] { ("CharmPerson", (object)100), ("Sleep", 100), ("Summon", 100) },
            mob.Resists!.Select(resist => (resist.Type, resist.Percent)));
    }

    [Fact]
    public void TheList_NamesSkillsWeaponTypesAndSaves()
    {
        var mob = Single(SimpleMob(5000, resists: "324 100 375 50 402 90 1004 20 -1"));

        Assert.Equal(
            new[] { "Bash", "Pierce", "WeaponPierce", "MagicResistance" },
            mob.Resists!.Select(resist => resist.Type));
    }

    [Fact]
    public void TheList_LevelCodes_AreNamed()
    {
        var mob = Single(SimpleMob(5000, resists: "40 -103 7 -102 38 -101 26 -95 -1"));

        Assert.Equal(
            new object[] { "Level3", "Level2", "Level", -95 },
            mob.Resists!.Select(resist => resist.Percent));
    }

    [Fact]
    public void TheList_KeepsATypeItCannotName_AsItsNumber_WithAWarning()
    {
        var mob = Single(SimpleMob(5000, resists: "614 100 -1"));

        Assert.Equal(("614", (object)100), mob.Resists!.Select(resist => (resist.Type, resist.Percent)).Single());
        var message = Assert.Single(_log.Messages);
        Assert.Equal(LegacyImportSeverity.Warning, message.Severity);
        Assert.Equal("mob/test.mob #5000", message.Source);
        Assert.Contains("614", message.Text);
    }

    [Fact]
    public void TheList_SkipsAPercentLegacyCannotUse_WithAWarning()
    {
        var mob = Single(SimpleMob(5000, resists: "7 524432 38 100 -1"));

        Assert.Equal("Sleep", Assert.Single(mob.Resists!).Type);
        var message = Assert.Single(_log.Messages);
        Assert.Equal(LegacyImportSeverity.Warning, message.Severity);
        Assert.Contains("524432", message.Text);
    }

    private static string SimpleMob(
        int vnum,
        string attacks = "400 500 85 4d7+3 -1",
        string resists = "-1",
        string? rLine = null) => $"""
        #{vnum}
        lion~
        a hungry lion~
        A hungry lion is here.
        ~
        It looks hungry.
        ~
        1 0 g k 0 S
        25 0 -5 6d6+500
        {attacks}
        -1
        {resists}
        425 145000 8 8 1

        """ + (rLine is null ? "" : $"R\n{rLine}\n");

    /// <summary>Legacy's long format: abilities, points, conditions, then the five values (db.c:1561-1596).</summary>
    private static string OldFormatMob(int vnum, string resistances) => $"""
        #{vnum}
        legacy brute~
        A legacy brute~
        A legacy brute stands here.
        ~
        A brute with old formatting.
        ~
        8 3 32 7 200  10 11 12 13 14 15
        20 30 4 150 160 200 300 8 8 1 5 180 190 200
        99 98 97
        {resistances}
        407 500 80 2d1+0 -1
        -1
        -1

        """;

    private MobContent Single(string text) => Load(text)[0];

    private List<MobContent> Load(string text)
    {
        var path = Path.Combine(_folder, "test.mob");
        File.WriteAllText(path, text + "$~\n");
        return LegacyMobImporter.Load(
            new[] { new LegacySourceFile(path, "mob/test.mob", IsIndexed: true) }, _log, CancellationToken.None);
    }
}

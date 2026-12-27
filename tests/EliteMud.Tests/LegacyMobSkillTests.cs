using EliteMud.Game;
using EliteMud.Legacy.Import;
using EliteMud.Server;
using EliteMud.Tests.Server;

namespace EliteMud.Tests;

/// <summary>
/// A mob's skills as the import writes them, by the names of the files in content/rules/skills
/// (docs/intents/54-mob-skills.md). Legacy: load_mobiles (db.c:1504)
/// </summary>
public sealed class LegacyMobSkillTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"elitemud-mobskill-{Guid.NewGuid():N}");
    private readonly LegacyImportLog _log = new();

    public LegacyMobSkillTests()
    {
        Directory.CreateDirectory(_folder);
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void TheNames_AreTheContents_ForAll88()
    {
        var names = ContentLoader.MobSkills(Path.Combine(RealWorld.RepositoryRoot, "content")).Names;

        Assert.All(Enumerable.Range(300, 88), number =>
            Assert.Equal(names.NameOf(new SkillId(number)), LegacyImportLookup.SkillFromIndex(number)));
        Assert.Null(LegacyImportLookup.SkillFromIndex(299));
        Assert.Null(LegacyImportLookup.SkillFromIndex(388));
    }

    [Fact]
    public void ItsOwnSkills_AreNamesAndPercents()
    {
        var mob = Load("317 90 318 0 324 -101 328 -102 304 -103 -1");

        Assert.Equal(
            new Dictionary<string, object>
            {
                ["dual-wield"] = 90, ["dodge"] = 0, ["bash"] = "Level", ["parry"] = "Level2", ["second-attack"] = "Level3"
            },
            mob.Skills);
        Assert.Empty(_log.Messages);
    }

    [Fact]
    public void AMobWithoutSkillsOfItsOwn_HasNone()
    {
        Assert.Null(Load("-1").Skills);
        Assert.Empty(_log.Messages);
    }

    /// <summary>The tawny lion's claw (12035) is 385 in legacy's file.</summary>
    [Fact]
    public void MoreThan100_Is100_AndLogged()
    {
        var skill = Assert.Single(Load("384 385 -1").Skills!);

        Assert.Equal(("claw", (object)100), (skill.Key, skill.Value));
        var message = Assert.Single(_log.Messages);
        Assert.Equal("mob/test.mob #5000", message.Source);
        Assert.Contains("385", message.Text);
    }

    [Fact]
    public void ANumberThatIsNoSkill_IsLeftOut_AndLogged()
    {
        var skill = Assert.Single(Load("399 50 323 60 -1").Skills!);

        Assert.Equal("kick", skill.Key);
        Assert.Contains("399", Assert.Single(_log.Messages).Text);
    }

    // ===== Skills in the attack list (docs/intents/55-triggers.md) =====

    /// <summary>In the order they are written; pugilism does nothing there in legacy, so the log says it is gone.</summary>
    [Fact]
    public void InTheAttackList_KickBashDisarmAndCircle_AreTriggers_AndAnotherIsLeftOut()
    {
        var mob = Load("-1", "324 500 12 0d0 400 500 85 4d7+3 323 500 5 0d0 345 500 10 0d0 372 500 20 0d0 329 500 7 0d0 -1");

        Assert.Equal(
            [("bash", 12), ("kick", 5), ("disarm-foe", 10), ("circle-around", 20)],
            mob.Triggers!.Select(trigger => (trigger.Key, trigger.Value)));
        Assert.Equal("hit", Assert.Single(mob.Attacks!).Type);
        var message = Assert.Single(_log.Messages);
        Assert.Equal(("Mob triggers", "mob/test.mob #5000"), (message.Category, message.Source));
        Assert.StartsWith($"{LegacyImportLookup.SkillFromIndex(329)} 7 left out", message.Text);
    }

    [Fact]
    public void AMobWithoutASkillInItsAttackList_HasNoTriggers()
    {
        Assert.Null(Load("-1").Triggers);
        Assert.Empty(_log.Messages);
    }

    [Theory]
    [InlineData("324 0 30 0d0 324 0 20 0d0 -1", 50, false)]
    [InlineData("324 0 870 0d0 -1", 100, true)]
    [InlineData("324 0 -5 0d0 -1", 0, true)]
    public void TheChance_IsAddedUp_AndKeptWithin100(string attacks, int chance, bool logged)
    {
        var trigger = Assert.Single(Load("-1", attacks).Triggers!);

        Assert.Equal(("bash", chance), (trigger.Key, trigger.Value));
        Assert.Equal(logged ? 1 : 0, _log.Messages.Count);
    }

    private MobContent Load(string skills, string attacks = "400 500 85 4d7+3 -1")
    {
        var path = Path.Combine(_folder, "test.mob");
        File.WriteAllText(path, $"""
            #5000
            lion~
            a hungry lion~
            A hungry lion is here.
            ~
            It looks hungry.
            ~
            1 0 g k 0 S
            25 0 -5 6d6+500
            {attacks}
            {skills}
            -1
            425 145000 8 8 1
            $~

            """);
        return Assert.Single(LegacyMobImporter.Load(
            new[] { new LegacySourceFile(path, "mob/test.mob", IsIndexed: true) }, _log, CancellationToken.None));
    }
}

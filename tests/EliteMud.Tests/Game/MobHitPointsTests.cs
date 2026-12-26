using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Game;

/// <summary>Each mob rolls its own hit points when it enters the world, here the real young spiders (60d10+10).</summary>
public class MobHitPointsTests
{
    private const int Lair = 6301;

    private static readonly MobDefinition Spider = RealWorld.State.MobDefinitions[6301];

    [Fact]
    public void TwoSpiders_RollTheirOwn_AndStartWithAllOfThem()
    {
        var spiders = TwoSpiders(new Random(1));

        Assert.NotEqual(spiders[0].MaxHitPoints, spiders[1].MaxHitPoints);
        Assert.All(spiders, spider =>
        {
            Assert.InRange(spider.MaxHitPoints, 70, 610);
            Assert.Equal(spider.MaxHitPoints, spider.HitPoints);
        });
    }

    /// <summary>The world rolls with the dice it was given.</summary>
    [Theory]
    [InlineData(1, 70)]
    [InlineData(10, 610)]
    public void TheWorldsDice_DecideTheRoll(int die, int hitPoints) =>
        Assert.All(TwoSpiders(new FixedRandom(die)), spider => Assert.Equal(hitPoints, spider.MaxHitPoints));

    [Fact]
    public void Healing_StopsAtItsOwnMaximum()
    {
        var spider = new MobInstance(1, Spider, new FixedRandom(1)) { HitPoints = 5 };
        var rules = RulesContentLoader.Load(Path.Combine(RealWorld.RepositoryRoot, "content")).Rules;
        var maximum = new EffectiveStats(rules).Read<MaxHit>(spider).Value;

        spider.RestoreHitPoints(1000, maximum);

        Assert.Equal(70, spider.HitPoints);
    }

    [Fact]
    public void MoreThanAShort_IsCapped() =>
        Assert.Equal(short.MaxValue, new MobInstance(1, Spider with { HitDice = 40000 }).MaxHitPoints);

    /// <summary>Two of them, put in the world by a zone reset.</summary>
    private static IReadOnlyList<MobInstance> TwoSpiders(Random dice)
    {
        var load = new ZoneResetDefinition("LoadMob", ObjectId: null, MobId: Spider.Id, RoomId: Lair, MaxExisting: 2,
            SpawnChance: 100, EquipSlot: null, ContainerId: null, DoorDirection: null, DoorState: null, IfFlag: false);
        var world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition>
            {
                [Lair] = new(Lair, "Lair", "Desc", new List<ExitDefinition>())
            }),
            new Dictionary<int, MobDefinition> { [Spider.Id] = Spider },
            new Dictionary<int, ObjectDefinition>(),
            new Dictionary<int, List<MobInstance>>(),
            new Dictionary<int, List<ObjectInstance>>(),
            new List<ZoneDefinition> { new(63, "Arachnos", new RoomRange(Lair, Lair), "ResetAlways", [load, load]) },
            dice);
        world.ResetZone(63);

        var spiders = world.Population.MobsIn(Lair).ToList();
        Assert.Equal(2, spiders.Count);
        return spiders;
    }
}

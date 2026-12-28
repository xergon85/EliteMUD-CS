using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;
namespace EliteMud.Tests.Game;

/// <summary>
/// The one place effective stats are worked out (#80): base + affects + gear, for players and mobs, within legacy's
/// limits (stat_check; #88). A human's ability maximum is 18; a mob's is 25.
/// </summary>
public class EffectiveStatsTests
{
    private const int Room = 3002;
    private const int Gauntlets = 300;
    private const int Plate = 301;

    private static readonly string Content = Path.Combine(RealWorld.RepositoryRoot, "content");
    private static readonly RulesContent Rules = RulesContentLoader.Load(Content).Rules;

    private readonly WorldState _world;
    private readonly EffectiveStats _stats;
    private readonly PlayerState _player;
    private readonly MobInstance _mob;

    public EffectiveStatsTests()
    {
        var mobDefinition = new MobDefinition(
            100, "rat", "a rat", "A rat is here.", "Desc", 5, "Animal", "None",
            new List<string>(), new StatBlock(10, 11, 12, 13, 14, 15),
            new List<string>(), 40, 100, 0, new List<MobAttack>(), new MobCombat(3, 4));
        _mob = new MobInstance(1, mobDefinition);

        _world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition>
            {
                [Room] = new(Room, "Arena", "Desc", new List<ExitDefinition>())
            }),
            new Dictionary<int, MobDefinition> { [100] = mobDefinition },
            new Dictionary<int, ObjectDefinition>
            {
                [Gauntlets] = Item(Gauntlets, "gauntlets",
                    new StatModifier<Strength>(2), new StatModifier<Hitroll>(1)),
                [Plate] = Item(Plate, "plate",
                    new StatModifier<ArmorClass>(-30), new StatModifier<SavingMagic>(-2))
            },
            new Dictionary<int, List<MobInstance>> { [Room] = new() { _mob } },
            new Dictionary<int, List<ObjectInstance>> { [Room] = new() },
            new List<ZoneDefinition>());
        _stats = new EffectiveStats(Rules);

        _player = new PlayerState(1, "Tester", Room, level: 30, "warrior", "human", sex: Sex.Male)
        {
            Strength = 14,
            Hitroll = 2,
            ArmorClass = 100,
            MaxHitPoints = 50,
            MaxMana = 20
        };
    }

    [Fact]
    public void APlayersStat_IsBasePlusAffectsPlusGear()
    {
        Wear(Gauntlets, EquipmentSlot.Hands);
        _player.AddAffect(TestAffects.Of(new StatModifier<Strength>(1)));

        Assert.Equal(14 + 1 + 2, _stats.Read<Strength>(_player).Value);
        Assert.Equal(1, _stats.Breakdown<Strength>(_player).Affects);
        Assert.Equal(2, _stats.Breakdown<Strength>(_player).Gear);
        Assert.Equal(2 + 1, _stats.Read<Hitroll>(_player).Value);
    }

    /// <summary>Legacy stat_check: a player's ability stops at the race's maximum and never goes below 0.</summary>
    [Theory]
    [InlineData("human", 6, 18)]
    [InlineData("troll", 6, 20)]
    [InlineData("human", -20, 0)] // below the old floor of 3
    [InlineData("no-such-race", 20, 25)]
    public void APlayersAbility_StaysWithinTheirRacesLimits(string race, int modifier, int strength)
    {
        _player.Race = race;
        _player.AddAffect(TestAffects.Of(new StatModifier<Strength>(modifier)));

        Assert.Equal(strength, _stats.Read<Strength>(_player).Value);
    }

    /// <summary>Gear can't take a human past 18 either (#88): 17 with two pairs of +2 gauntlets is 18.</summary>
    [Fact]
    public void Gear_CantTakeAHumanPastTheirRacesMaximum()
    {
        _player.Strength = 17;
        Wear(Gauntlets, EquipmentSlot.Hands);
        Wear(Gauntlets, EquipmentSlot.Arms);

        Assert.Equal(4, _stats.Breakdown<Strength>(_player).Gear);
        Assert.Equal(18, _stats.Read<Strength>(_player).Value);
    }

    [Fact]
    public void AMobsStat_IsItsContentPlusAffectsPlusGear_Within0To25()
    {
        _mob.Equip(_world.CreateObjectInstance(Gauntlets)!, EquipmentSlot.Hands);
        _mob.AddAffect(TestAffects.Of(new StatModifier<Hitroll>(2)));

        Assert.Equal(10 + 2, _stats.Read<Strength>(_mob).Value);
        Assert.Equal(11, _stats.Read<Dexterity>(_mob).Value);
        Assert.Equal(15, _stats.Read<Charisma>(_mob).Value);
        Assert.Equal(3 + 2 + 1, _stats.Read<Hitroll>(_mob).Value);
        Assert.Equal(4, _stats.Read<Damroll>(_mob).Value);
        Assert.Equal(100, _stats.Read<MaxHit>(_mob).Value);

        _mob.AddAffect(TestAffects.Of(new StatModifier<Strength>(40)));
        Assert.Equal(25, _stats.Read<Strength>(_mob).Value);
    }

    /// <summary>Armor class counts affects and gear; lower is better.</summary>
    [Fact]
    public void ArmorClass_CountsAffectsAndGear()
    {
        Wear(Plate, EquipmentSlot.Body);
        _player.AddAffect(TestAffects.Of(new StatModifier<ArmorClass>(-20)));

        Assert.Equal(100 - 30 - 20, _stats.Read<ArmorClass>(_player).Value);
        Assert.Equal(40, _stats.Read<ArmorClass>(_mob).Value);
    }

    [Fact]
    public void MaxHitPoints_AreAtLeastOne_AndManaAtLeastZero()
    {
        _player.AddAffect(TestAffects.Of(new StatModifier<MaxHit>(-500)));
        _player.AddAffect(TestAffects.Of(new StatModifier<MaxMana>(-500))); // one affect per source

        Assert.Equal(1, _stats.Read<MaxHit>(_player).Value);
        Assert.Equal(0, _stats.Read<MaxMana>(_player).Value);
    }

    /// <summary>A player's resistances start at 0 (legacy db.c:3191): only affects and gear count.</summary>
    [Fact]
    public void APlayersResistance_IsAffectsPlusGear()
    {
        Wear(Plate, EquipmentSlot.Body);
        _player.AddAffect(TestAffects.Of(new StatModifier<SavingMagic>(-1)));

        Assert.Equal(-3, _stats.Read<SavingMagic>(_player).Value);
    }

    /// <summary>A mob's four saves start at its level / 2, its magic resistance at 0 (legacy db.c:1669).</summary>
    [Theory]
    [InlineData("saving_physical", 10)]
    [InlineData("saving_mental", 10)]
    [InlineData("saving_magic", 10)]
    [InlineData("saving_poison", 10)]
    [InlineData("magic_resistance", 0)]
    public void AMobsResistance_StartsAtLegacysDefault(string resistance, int value)
    {
        var mob = new MobInstance(2, _mob.Definition with { Level = 20 });

        Assert.Equal(value, _stats.Read(mob, resistance));
        mob.AddAffect(TestAffects.Of(TestAffects.Bonus(resistance, 5)));
        Assert.Equal(value + 5, _stats.Read(mob, resistance));
    }

    /// <summary>
    /// A legacy R line of "-1 -1 30 -1 50" on a level 20 mob: what it gives counts, the rest stays at the default.
    /// </summary>
    [Theory]
    [InlineData("saving_physical", 10)]
    [InlineData("saving_mental", 10)]
    [InlineData("saving_magic", 30)]
    [InlineData("saving_poison", 10)]
    [InlineData("magic_resistance", 50)]
    public void AMobsOwnSaves_ReplaceTheDefault(string resistance, int value)
    {
        var mob = new MobInstance(2, _mob.Definition with
        {
            Level = 20,
            Saves = new MobSaves(Magic: 30, MagicResistance: 50)
        });

        Assert.Equal(value, _stats.Read(mob, resistance));
        mob.AddAffect(TestAffects.Of(TestAffects.Bonus(resistance, 5)));
        Assert.Equal(value + 5, _stats.Read(mob, resistance));
    }

    /// <summary>Legacy stat_check caps the 18/xx bonus at 100; mobs have none.</summary>
    [Fact]
    public void ExceptionalStrength_IsAtMost100()
    {
        _player.StrengthAdd = 120;

        Assert.Equal(100, _stats.StrengthAdd(_player));
        Assert.Equal(0, _stats.StrengthAdd(_mob));
    }

    /// <summary>Legacy get_thaco(): from the class (a level 30 warrior: 20 − 30 / 3); 20 for a mob or no class.</summary>
    [Fact]
    public void Thac0_ComesFromTheClass()
    {
        Assert.Equal(10, _stats.Thac0(_player));
        Assert.Equal(20, _stats.Thac0(_mob));
        Assert.Equal(20, _stats.Thac0(new PlayerState(2, "Nobody", Room, level: 30, "no-such-class")));
    }

    private void Wear(int objectId, EquipmentSlot slot) =>
        _player.Equip(_world.CreateObjectInstance(objectId), slot);


    private static ObjectDefinition Item(int id, string name, params IStatModifier[] modifiers) =>
        new(id, name, name, $"A {name} lies here.", "Desc", "Armor",
            new List<string>(), new List<string>(), null, new List<int>(), 10, 100, modifiers.ToList());
}

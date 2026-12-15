using EliteMud.Application.Commands;
using EliteMud.Application.Session;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Data.Entities;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Commands;
using EliteMud.Tests.Server;
using Microsoft.Extensions.Logging.Abstractions;

namespace EliteMud.Tests.Stats;

/// <summary>
/// Worn items count through their own source, bound to stats when they load; active affects still count by their
/// location codes (docs/intents/22-equipment-modifiers.md). The read, its breakdown and the stat display agree.
/// </summary>
public sealed class EquipmentModifierTests : IDisposable
{
    private const int Room = 3001;

    private static readonly RulesContent Rules =
        RulesContentLoader.Load(Path.Combine(RealWorld.RepositoryRoot, "content")).Rules;

    private readonly ZoneFolder _zones = new();
    private readonly EffectiveStats _stats = new(Rules);
    private readonly StatCommand _stat = new(Rules, new EffectiveStats(Rules));

    public void Dispose() => _zones.Dispose();

    /// <summary>
    /// Scenario 2: hitroll 1, a +3 ring in the new format and Bless's +2 are 6, whichever goes first: the ring first
    /// leaves 3, Bless first leaves 4, both gone 1. The breakdown and the stat display show the same.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARingAndBless_CountUntilTheyGo_WhicheverGoesFirst(bool ringFirst)
    {
        var ring = _zones.With(Ring(3050, "hitroll", 3)).Load(3050);
        var player = Player();
        player.Equip(new ObjectInstance(1, ring), EquipmentSlot.FingerRight);
        player.AddAffects(Bless());

        var both = _stats.Breakdown<Hitroll>(player);
        Assert.Equal((1, 3, 2, 6), (both.Base, both.Gear, both.Affects, both.Value));
        Assert.Equal(6, _stats.Read<Hitroll>(player).Value);
        Assert.Equal(6, _stats.Get(player, AffectLocation.Hitroll));
        Assert.Contains("Hitroll[#R6#N  Mod: #w5#N (#wEq: 3, Spell: 2#N)]", TestCommand.Run(_stat, player));

        if (ringFirst)
        {
            player.Unequip(EquipmentSlot.FingerRight);
            Assert.Equal(3, _stats.Read<Hitroll>(player).Value);
            Assert.Contains("Hitroll[#R3#N  Mod: #w2#N (#wSpell#N)]", TestCommand.Run(_stat, player));
        }
        else
        {
            player.TickAffects();
            Assert.Equal(4, _stats.Read<Hitroll>(player).Value);
            Assert.Contains("Hitroll[#R4#N  Mod: #w3#N (#wEq#N)]", TestCommand.Run(_stat, player));
        }

        player.Unequip(EquipmentSlot.FingerRight);
        player.TickAffects();
        Assert.Equal(1, _stats.Read<Hitroll>(player).Value);
        Assert.Contains("Hitroll[#R1#N]", TestCommand.Run(_stat, player));
    }

    /// <summary>
    /// Scenario 2: two identical +2 rings and Bless are 7; taking one off leaves 5, and the breakdown still tells which
    /// ring, in which slot, is left.
    /// </summary>
    [Fact]
    public void TwoIdenticalRings_CountApart_AndTheOneLeftIsKnown()
    {
        var ring = _zones.With(Ring(3051, "hitroll", 2)).Load(3051);
        var right = new ObjectInstance(1, ring);
        var left = new ObjectInstance(2, ring);
        var player = Player();
        player.Equip(right, EquipmentSlot.FingerRight);
        player.Equip(left, EquipmentSlot.FingerLeft);
        player.AddAffects(Bless());

        Assert.Equal(7, _stats.Read<Hitroll>(player).Value);

        player.Unequip(EquipmentSlot.FingerRight);
        var hitroll = _stats.Breakdown<Hitroll>(player);
        Assert.Equal(5, hitroll.Value);
        Assert.Equal([(new WornItem(EquipmentSlot.FingerLeft, left), 2)],
            hitroll.Modifiers.Where(modifier => modifier.Source is WornItem));
    }

    /// <summary>Scenario 2: a Bless saved before this change (location code 18 in the save) still counts.</summary>
    [Fact]
    public void ASavedBless_StillCounts_WithANewRing()
    {
        var ring = _zones.With(Ring(3050, "hitroll", 3)).Load(3050);
        var world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition> { [Room] = new(Room, "Temple", "", []) }),
            new Dictionary<int, MobDefinition>(), new Dictionary<int, ObjectDefinition> { [3050] = ring },
            new Dictionary<int, List<MobInstance>> { [Room] = [] },
            new Dictionary<int, List<ObjectInstance>> { [Room] = [] }, []);
        var character = new Character
        {
            Name = "Tester", Race = "human", CharacterClass = "warrior", Sex = "Male", Level = 30, RoomId = Room,
            Hitroll = 1, HitPoints = 100, MaxHitPoints = 100, CreatedAt = DateTime.UtcNow,
            Affects = $$"""[{"Type":{{(int)AffectType.Bless}},"Location":18,"Modifier":2,"DurationHours":5}]"""
        };

        var player = CharacterMapper.ToPlayerState(character, 1, world, NullLogger.Instance);
        player.Equip(world.CreateObjectInstance(3050)!, EquipmentSlot.FingerRight);

        var hitroll = _stats.Breakdown<Hitroll>(player);
        Assert.Equal((1, 3, 2, 6), (hitroll.Base, hitroll.Gear, hitroll.Affects, hitroll.Value));
    }

    /// <summary>
    /// Scenario 4: armor class 100, body armor of rating 3 (−9 on the body) with a flat −2, and the Armor spell's −20
    /// are 69: gear −11, affects −20. Taking the armor off gives 80, the spell running out 100. The flat −2 may be
    /// written in either old spelling or in the new format.
    /// </summary>
    [Theory]
    [InlineData("""
        "Affects": [ { "Location": "Armor", "Modifier": -2 } ]
        """)]
    [InlineData("""
        "Affects": [ { "Location": "AC", "Modifier": -2 } ]
        """)]
    [InlineData("""
        "Affects": [ { "Location": "ArmorClass", "Modifier": -2 } ]
        """)]
    [InlineData("""
        "modifiers": [ { "stat": "armor_class", "modifier": -2 } ]
        """)]
    public void BodyArmor_AFlatBonus_AndTheArmorSpell_MakeOneArmorClass(string flat)
    {
        var plate = _zones.With($$"""
            { "Id": 3060, "Name": "breastplate", "ShortDescription": "a breastplate", "Type": "Armor",
              "WearFlags": [ "Take", "Body" ], "Details": { "Armor": { "ArmorClass": 3, "HitPoints": 0 } }, {{flat}} }
            """).Load(3060);
        var player = Player();
        player.Equip(new ObjectInstance(1, plate), EquipmentSlot.Body);
        player.AddAffect(new Affect
        {
            Type = AffectType.Armor, Location = AffectLocation.ArmorClass, Modifier = -20, DurationHours = 0
        });

        var armor = _stats.Breakdown<ArmorClass>(player);
        Assert.Equal((100, -11, -20, 69), (armor.Base, armor.Gear, armor.Affects, armor.Value));
        Assert.Equal(69, _stats.Get(player, AffectLocation.ArmorClass));
        Assert.Contains("AC[#R69/10#N  Mod: #w-31/10#N (#wEq: -11/10, Spell: -20/10#N)]", TestCommand.Run(_stat, player));

        player.Unequip(EquipmentSlot.Body);
        Assert.Equal(80, _stats.Read<ArmorClass>(player).Value);

        player.TickAffects();
        Assert.Equal(100, _stats.Read<ArmorClass>(player).Value);
    }

    /// <summary>Scenario 4: taking off +10 max hit points at 110 of 110 leaves 110 of 100; nothing takes them away.</summary>
    [Fact]
    public void TakingOffMaxHitPoints_LeavesTheCurrentOnes()
    {
        var amulet = _zones.With(Ring(3052, "max_hit", 10)).Load(3052);
        var player = Player();
        player.MaxHitPoints = 100;
        player.Equip(new ObjectInstance(1, amulet), EquipmentSlot.Neck1);
        player.HitPoints = 110;
        Assert.Equal(110, _stats.Read<MaxHit>(player).Value);

        player.Unequip(EquipmentSlot.Neck1);

        Assert.Equal((110, 100), ((int)player.HitPoints, _stats.Read<MaxHit>(player).Value));
    }

    /// <summary>
    /// Scenario 4, the limits each stat kept from before, read by type and by location code alike: a human's
    /// abilities between 0 and 18, a mob's up to 25; max hit points at least 1, mana and movement at least 0 (a mob's
    /// start at 0); saves may go below 0 (a mob's start at level / 2); magic resistance has no limit of its own.
    /// </summary>
    [Theory]
    [InlineData(AffectLocation.Strength, 30, 18, 25)]
    [InlineData(AffectLocation.Dexterity, 30, 18, 25)]
    [InlineData(AffectLocation.Intelligence, 30, 18, 25)]
    [InlineData(AffectLocation.Wisdom, -30, 0, 0)]
    [InlineData(AffectLocation.Constitution, -30, 0, 0)]
    [InlineData(AffectLocation.Charisma, 30, 18, 25)]
    [InlineData(AffectLocation.MaxHit, -500, 1, 1)]
    [InlineData(AffectLocation.MaxMana, -500, 0, 0)]
    [InlineData(AffectLocation.MaxMovement, 7, 107, 7)]
    [InlineData(AffectLocation.SavingPhysical, -7, -7, 3)]
    [InlineData(AffectLocation.SavingMental, -7, -7, 3)]
    [InlineData(AffectLocation.SavingMagic, -7, -7, 3)]
    [InlineData(AffectLocation.SavingPoison, -7, -7, 3)]
    [InlineData(AffectLocation.MagicResistance, 120, 120, 120)]
    [InlineData(AffectLocation.Hitroll, -7, -7, -7)]
    [InlineData(AffectLocation.Damroll, 7, 7, 7)]
    public void EveryStat_KeepsItsLimits_ForPlayersAndMobs(AffectLocation code, int modifier, int player, int mob)
    {
        var human = Player();
        human.Hitroll = 0;
        human.MaxMovement = 100;
        var rat = new MobInstance(1, new MobDefinition(100, "rat", "a rat", "A rat is here.", "Desc", 20, "Animal",
            "None", [], new StatBlock(10, 10, 10, 10, 10, 10), [], 40, 100, 0, [], null));

        foreach (var (character, expected) in new (ICombatant, int)[] { (human, player), (rat, mob) })
        {
            character.AddAffect(new Affect
            {
                Type = AffectType.Bless, Location = code, Modifier = modifier, DurationHours = 5
            });

            Assert.Equal(expected, _stats.Get(character, code));
        }
    }

    /// <summary>Magic resistance from gear counts in full, and only the roll stops at 85 (legacy magic_resist).</summary>
    [Fact]
    public void MagicResistance_FromGear_CountsInFull_AndTheRollStopsAt85()
    {
        var charm = _zones.With(Ring(3053, "magic_resistance", 120)).Load(3053);
        var player = Player();
        player.Equip(new ObjectInstance(1, charm), EquipmentSlot.Neck1);

        Assert.Equal(120, _stats.Read<MagicResistance>(player).Value);
        Assert.True(new EffectiveStats(Rules, new FixedRandom(84)).MagicResists(player));
        Assert.False(new EffectiveStats(Rules, new FixedRandom(85)).MagicResists(player));
    }

    private static PlayerState Player() =>
        new(1, "Tester", Room, level: 30, "warrior", "human", sex: 1) { Hitroll = 1, ArmorClass = 100 };

    private static string Ring(int id, string stat, int amount) => $$"""
        { "Id": {{id}}, "Name": "ring", "ShortDescription": "a ring", "Type": "Worn", "WearFlags": [ "Take", "Finger" ],
          "modifiers": [ { "stat": "{{stat}}", "modifier": {{amount}} } ] }
        """;

    /// <summary>Bless as the spell makes it: hitroll +2 and the magic save +5, ending at the next tick.</summary>
    private static Affect[] Bless() =>
    [
        new() { Type = AffectType.Bless, Location = AffectLocation.Hitroll, Modifier = 2, DurationHours = 0 },
        new() { Type = AffectType.Bless, Location = AffectLocation.SavingMagic, Modifier = 5, DurationHours = 0 }
    ];
}

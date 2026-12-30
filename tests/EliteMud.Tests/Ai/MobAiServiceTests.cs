using EliteMud.Application.Ai;
using EliteMud.Application.Combat;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Ai;

/// <summary>
/// Tests for MobAiService behaviors.
/// Tests aggressive behavior, wandering, memory system, scavenger and sentinel. What a mob's first blow does, and what
/// those in the room read of it, is in <see cref="EliteMud.Tests.Combat.FirstAttackTests"/>.
/// Legacy reference: mobile_activity() in mobact.c:101-273
/// </summary>
public class MobAiServiceTests : IDisposable
{
    /// <summary>Nobody here reads anything.</summary>
    private static readonly ShowMessages Unseen = (_, _) => Task.CompletedTask;

    private readonly List<TestGame> _games = [];

    public void Dispose() => _games.ForEach(game => game.Dispose());

    // ===== Aggressive Behavior Tests =====

    [Fact]
    public async Task Aggressive_AttacksPlayerInRoom()
    {
        // Arrange
        var (service, worldState) = CreateTestEnvironment();
        var mob = CreateMob(1, "wolf", flags: new[] { "AGGRESSIVE" });
        var player = CreatePlayer(1, roomId: 100, alignment: 0);
        AddMobToWorld(worldState, mob, 100);
        EnterGame(worldState, player);

        // Act
        await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);

        // Assert - Mob should attack player, and gets into position in the round
        Assert.NotNull(mob.Fighting);
        Assert.Same(player, mob.Fighting);
        Assert.Equal(Position.Standing, mob.Position);
        Assert.Equal(0, mob.WaitState);
        
        // Player should fight back
        Assert.NotNull(player.Fighting);
        Assert.Same(mob, player.Fighting);
        Assert.Equal(Position.Fighting, player.Position);
    }

    /// <summary>
    /// A conscious player gets up as the fight starts. Whether the stunned and the dying stay down is a question for their
    /// hit points, now that a blow has hurt them (<see cref="EliteMud.Tests.Combat.FightingTests"/>).
    /// </summary>
    [Theory]
    [InlineData(Position.Sitting)]
    [InlineData(Position.Resting)]
    [InlineData(Position.Sleeping)]
    public async Task Aggressive_GetsAConsciousPlayerUp(Position before)
    {
        var (service, worldState) = CreateTestEnvironment();
        var mob = CreateMob(1, "wolf", flags: new[] { "AGGRESSIVE" });
        var player = CreatePlayer(1, roomId: 100, position: before);
        AddMobToWorld(worldState, mob, 100);
        EnterGame(worldState, player);

        await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);

        Assert.Same(mob, player.Fighting);
        Assert.Equal(Position.Fighting, player.Position);
    }

    /// <summary>They keep their opponent, and whoever was knocked down in the other fight stays down.</summary>
    [Theory]
    [InlineData(Position.Sitting)]
    [InlineData(Position.Fighting)]
    [InlineData(Position.Standing)]
    public async Task Aggressive_APlayerInAnotherFight_GetsNobodyUp(Position position)
    {
        var (service, worldState) = CreateTestEnvironment();
        var first = CreateMob(1, "bear");
        var second = CreateMob(2, "wolf", flags: new[] { "AGGRESSIVE" });
        var player = CreatePlayer(1, roomId: 100, position: position);
        player.Fighting = first;
        first.Fighting = player;
        AddMobToWorld(worldState, first, 100);
        AddMobToWorld(worldState, second, 100);
        EnterGame(worldState, player);

        await service.ProcessMobTickAsync(second, 100, worldState, Unseen);

        Assert.Same(player, second.Fighting);
        Assert.Same(first, player.Fighting);
        Assert.Equal(position, player.Position);
    }

    [Fact]
    public async Task Aggressive_DoesNotAttackWhenNoPlayers()
    {
        // Arrange
        var (service, worldState) = CreateTestEnvironment();
        var mob = CreateMob(1, "wolf", flags: new[] { "AGGRESSIVE" });
        AddMobToWorld(worldState, mob, 100);

        // Act
        await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);

        // Assert - Mob should not be fighting
        Assert.Null(mob.Fighting);
        Assert.Equal(Position.Standing, mob.Position);
    }

    [Fact]
    public async Task Aggressive_DoesNotAttackWhenAlreadyFighting()
    {
        // Arrange
        var (service, worldState) = CreateTestEnvironment();
        var mob = CreateMob(1, "wolf", flags: new[] { "AGGRESSIVE" });
        var player1 = CreatePlayer(1, roomId: 100);
        var player2 = CreatePlayer(2, roomId: 100);
        mob.Fighting = player1; // Already fighting player 1
        mob.Position = Position.Fighting;
        AddMobToWorld(worldState, mob, 100);
        EnterGame(worldState, player1);
        EnterGame(worldState, player2);

        // Act
        await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);

        // Assert - Mob should still be fighting player 1, not switch to player 2
        Assert.Same(player1, mob.Fighting);
    }

    [Fact]
    public async Task AggressiveEvil_AttacksEvilPlayers()
    {
        // Arrange
        var (service, worldState) = CreateTestEnvironment();
        var mob = CreateMob(1, "paladin", flags: new[] { "AGGRESSIVE", "AGGRESSIVEEVIL" });
        var evilPlayer = CreatePlayer(1, roomId: 100, alignment: -500); // Evil
        AddMobToWorld(worldState, mob, 100);
        EnterGame(worldState, evilPlayer);

        // Act
        await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);

        // Assert - Mob should attack evil player
        Assert.NotNull(mob.Fighting);
        Assert.Same(evilPlayer, mob.Fighting);
    }

    [Fact]
    public async Task AggressiveEvil_DoesNotAttackGoodPlayers()
    {
        // Arrange
        var (service, worldState) = CreateTestEnvironment();
        var mob = CreateMob(1, "paladin", flags: new[] { "AGGRESSIVE", "AGGRESSIVEEVIL" });
        var goodPlayer = CreatePlayer(1, roomId: 100, alignment: 500); // Good
        AddMobToWorld(worldState, mob, 100);
        EnterGame(worldState, goodPlayer);

        // Act
        await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);

        // Assert - Mob should NOT attack good player
        Assert.Null(mob.Fighting);
    }

    [Fact]
    public async Task AggressiveGood_AttacksGoodPlayers()
    {
        // Arrange
        var (service, worldState) = CreateTestEnvironment();
        var mob = CreateMob(1, "demon", flags: new[] { "AGGRESSIVE", "AGGRESSIVEGOOD" });
        var goodPlayer = CreatePlayer(1, roomId: 100, alignment: 500); // Good
        AddMobToWorld(worldState, mob, 100);
        EnterGame(worldState, goodPlayer);

        // Act
        await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);

        // Assert - Mob should attack good player
        Assert.NotNull(mob.Fighting);
        Assert.Same(goodPlayer, mob.Fighting);
    }

    [Fact]
    public async Task AggressiveNeutral_AttacksNeutralPlayers()
    {
        // Arrange
        var (service, worldState) = CreateTestEnvironment();
        var mob = CreateMob(1, "extremist", flags: new[] { "AGGRESSIVE", "AGGRESSIVENEUTRAL" });
        var neutralPlayer = CreatePlayer(1, roomId: 100, alignment: 0); // Neutral
        AddMobToWorld(worldState, mob, 100);
        EnterGame(worldState, neutralPlayer);

        // Act
        await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);

        // Assert - Mob should attack neutral player
        Assert.NotNull(mob.Fighting);
        Assert.Same(neutralPlayer, mob.Fighting);
    }

    [Fact]
    public async Task Wimpy_DoesNotAttackAwakePlayers()
    {
        // Arrange
        var (service, worldState) = CreateTestEnvironment();
        var mob = CreateMob(1, "coward", flags: new[] { "AGGRESSIVE", "WIMPY" });
        var awakePlayer = CreatePlayer(1, roomId: 100, position: Position.Standing);
        AddMobToWorld(worldState, mob, 100);
        EnterGame(worldState, awakePlayer);

        // Act
        await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);

        // Assert - Wimpy mob should NOT attack awake player
        Assert.Null(mob.Fighting);
    }

    [Fact]
    public async Task Aggressive_IgnoresPlayersInOtherRooms()
    {
        var (service, worldState) = CreateTestEnvironment();
        var mob = CreateMob(1, "wolf", flags: new[] { "AGGRESSIVE" });
        var player = CreatePlayer(1, roomId: 101);
        AddMobToWorld(worldState, mob, 100);
        EnterGame(worldState, player);

        await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);

        Assert.Null(mob.Fighting);
    }

    /// <summary>It wanders first, and the attack rules want both in the same room.</summary>
    [Fact]
    public async Task Aggressive_HavingJustWanderedOff_LeavesThePlayerAlone()
    {
        var (service, worldState) = CreateTestEnvironment(roomsWithExits: true, random: new FixedRandom(0));
        var mob = CreateMob(1, "wolf", flags: new[] { "AGGRESSIVE" });
        var player = CreatePlayer(1, roomId: 100);
        AddMobToWorld(worldState, mob, 100);
        EnterGame(worldState, player);

        await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);

        Assert.Equal(101, mob.RoomId);
        Assert.Null(mob.Fighting);
        Assert.Null(player.Fighting);
    }

    // ===== Memory Behavior Tests =====

    [Fact]
    public async Task Memory_AttacksRememberedPlayerInSameRoom()
    {
        // Arrange
        var (service, worldState) = CreateTestEnvironment();
        var mob = CreateMob(1, "vengeful wolf", flags: new[] { "MEMORY" });
        var player = CreatePlayer(1, roomId: 100);
        mob.RememberPlayer(player.Id); // Mob remembers this player
        AddMobToWorld(worldState, mob, 100);
        EnterGame(worldState, player);

        // Act
        await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);

        // Assert - Mob should attack remembered player
        Assert.NotNull(mob.Fighting);
        Assert.Same(player, mob.Fighting);
    }

    [Fact]
    public async Task Memory_DoesNotAttackInLawfulRoom()
    {
        // Arrange
        var (service, worldState) = CreateTestEnvironment(lawfulRoom: true);
        var mob = CreateMob(1, "vengeful wolf", flags: new[] { "MEMORY" });
        var player = CreatePlayer(1, roomId: 100);
        mob.RememberPlayer(player.Id);
        AddMobToWorld(worldState, mob, 100);
        EnterGame(worldState, player);

        // Act
        await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);

        // Assert - Mob should NOT attack in lawful room
        Assert.Null(mob.Fighting);
    }

    [Fact]
    public async Task Memory_DoesNotAttackUnrememberedPlayers()
    {
        // Arrange
        var (service, worldState) = CreateTestEnvironment();
        var mob = CreateMob(1, "wolf", flags: new[] { "MEMORY" });
        var player = CreatePlayer(1, roomId: 100);
        // Don't add player to memory
        AddMobToWorld(worldState, mob, 100);
        EnterGame(worldState, player);

        // Act
        await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);

        // Assert - Mob should NOT attack unremembered player
        Assert.Null(mob.Fighting);
    }

    [Fact]
    public async Task Memory_RememberingSomeoneElse_LeavesThePlayerHereAlone()
    {
        var (service, worldState) = CreateTestEnvironment();
        var mob = CreateMob(1, "wolf", flags: new[] { "MEMORY" });
        var player = CreatePlayer(1, roomId: 100);
        mob.RememberPlayer(2); // someone not in the game
        AddMobToWorld(worldState, mob, 100);
        EnterGame(worldState, player);

        await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);

        Assert.Null(mob.Fighting);
    }

    // ===== Wandering Behavior Tests =====

    [Fact]
    public async Task Wandering_MobCanMoveToAdjacentRoom()
    {
        // Arrange - a roll of 0 is "north", the only exit from room 100
        var (service, worldState) = CreateTestEnvironment(roomsWithExits: true, random: new FixedRandom(0));
        var mob = CreateMob(1, "wanderer");
        AddMobToWorld(worldState, mob, 100);

        // Act
        await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);

        // Assert
        Assert.Contains(worldState.Population.MobsIn(101), m => m.InstanceId == 1);
        Assert.DoesNotContain(worldState.Population.MobsIn(100), m => m.InstanceId == 1);
    }

    [Fact]
    public async Task Wandering_DoesNotPassClosedExit()
    {
        // Arrange - same setup as above, but the north exit is closed
        var (service, worldState) = CreateTestEnvironment(roomsWithExits: true, random: new FixedRandom(0));
        var mob = CreateMob(1, "wanderer");
        AddMobToWorld(worldState, mob, 100);
        CloseExit(worldState, 100, Direction.North);

        // Act
        await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);

        // Assert
        Assert.Contains(worldState.Population.MobsIn(100), m => m.InstanceId == 1);
    }

    [Fact]
    public async Task Wandering_DoesNotMoveWhenNotStanding()
    {
        // Arrange
        var (service, worldState) = CreateTestEnvironment(roomsWithExits: true);
        var mob = CreateMob(1, "sleeper");
        mob.Position = Position.Sleeping;
        AddMobToWorld(worldState, mob, 100);

        // Act - Try multiple times
        for (int i = 0; i < 50; i++)
        {
            await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);
        }

        // Assert - Mob should NOT have moved (still in room 100)
        Assert.NotEmpty(worldState.Population.MobsIn(100).Where(m => m.InstanceId == 1));
        Assert.Empty(worldState.Population.MobsIn(101).Where(m => m.InstanceId == 1));
    }

    [Fact]
    public async Task Wandering_DoesNotEnterNoMobRoom()
    {
        // Arrange
        var (service, worldState) = CreateTestEnvironment(roomsWithExits: true, noMobTarget: true);
        var mob = CreateMob(1, "wanderer");
        AddMobToWorld(worldState, mob, 100);

        // Act - Try multiple times
        for (int i = 0; i < 100; i++)
        {
            await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);
        }

        // Assert - Mob should NOT have moved to NO_MOB room
        Assert.Empty(worldState.Population.MobsIn(101).Where(m => m.InstanceId == 1));
    }

    [Fact]
    public async Task StayZone_DoesNotLeaveZone()
    {
        // Arrange
        var (service, worldState) = CreateTestEnvironment(roomsWithExits: true, differentZones: true);
        var mob = CreateMob(1, "guard", flags: new[] { "STAYZONE" });
        AddMobToWorld(worldState, mob, 100);

        // Act - Try multiple times
        for (int i = 0; i < 100; i++)
        {
            await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);
        }

        // Assert - Mob should NOT have left zone (room 101 is different zone)
        Assert.Empty(worldState.Population.MobsIn(101).Where(m => m.InstanceId == 1));
    }

    // ===== Position/State Tests =====

    [Fact]
    public async Task ProcessMobTick_SkipsWhenNotAwake()
    {
        // Arrange
        var (service, worldState) = CreateTestEnvironment();
        var mob = CreateMob(1, "sleepy cat", flags: new[] { "AGGRESSIVE" });
        mob.Position = Position.Dead; // Not awake
        var player = CreatePlayer(1, roomId: 100);
        AddMobToWorld(worldState, mob, 100);
        EnterGame(worldState, player);

        // Act
        await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);

        // Assert - Mob should NOT process AI (dead/not awake)
        Assert.Null(mob.Fighting);
    }

    [Fact]
    public async Task ProcessMobTick_SkipsInvalidRoom()
    {
        // Arrange
        var (service, worldState) = CreateTestEnvironment();
        var mob = CreateMob(1, "cat", flags: new[] { "AGGRESSIVE" });
        var player = CreatePlayer(1, roomId: 100);
        EnterGame(worldState, player);

        // Act
        await service.ProcessMobTickAsync(mob, -1, worldState, Unseen);

        // Assert - Should not crash or process (invalid room)
        Assert.Null(mob.Fighting);
    }

    // ===== Scavenger Tests =====

    [Fact]
    public async Task Scavenger_PicksUpMostValuableItem()
    {
        // Arrange
        var (service, worldState) = CreateTestEnvironment();
        var mob = CreateMob(1, "rat", flags: new[] { "SCAVENGER" });
        AddMobToWorld(worldState, mob, 100);
        
        // Create objects with different values
        var cheapSword = CreateTestObject(1, "sword", cost: 10);
        var valuableRing = CreateTestObject(2, "ring", cost: 100);
        var cheapBread = CreateTestObject(3, "bread", cost: 1);
        AddObjectToRoom(worldState, cheapSword, 100);
        AddObjectToRoom(worldState, valuableRing, 100);
        AddObjectToRoom(worldState, cheapBread, 100);
        
        // Act - Try multiple times (9% chance per tick)
        bool picked = false;
        for (int i = 0; i < 200; i++)
        {
            await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);
            if (mob.Inventory.Any())
            {
                picked = true;
                break;
            }
        }
        
        // Assert - Should pick most valuable (ring)
        Assert.True(picked, "Scavenger should have picked up an item");
        Assert.Contains(2, mob.Inventory.Select(item => item.InstanceId)); // Ring instance ID
        Assert.Single(mob.Inventory);
    }

    /// <summary>Corpses are "no sweep". What lies beside one is still picked up. Legacy: MOB_CAN_GET_OBJ in utils.h:387</summary>
    [Fact]
    public async Task Scavenger_LeavesCorpsesAlone()
    {
        var (service, worldState) = CreateTestEnvironment();
        var mob = CreateMob(1, "rat", flags: new[] { "SCAVENGER" });
        AddMobToWorld(worldState, mob, 100);
        var corpse = worldState.CreateMobCorpse(CreateMob(2, "halfling"), 100);
        Assert.True(corpse.Definition.Cost > 2);
        AddObjectToRoom(worldState, CreateTestObject(1, "bread", cost: 2), 100);

        for (int i = 0; i < 500; i++)
        {
            await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);
        }

        Assert.Equal([1], mob.Inventory.Select(item => item.InstanceId));
        Assert.Equal([corpse], worldState.GetObjectsInRoom(100));
    }

    /// <summary>With 500 tries it would have taken it. Legacy: MOB_CAN_GET_OBJ in utils.h:387</summary>
    [Fact]
    public async Task Scavenger_LeavesWhatItCantSee_UntilItSees()
    {
        var (service, worldState) = CreateTestEnvironment();
        var mob = CreateMob(1, "rat", flags: new[] { "SCAVENGER" });
        AddMobToWorld(worldState, mob, 100);
        var ring = CreateTestObject(1, "ring", cost: 100);
        AddObjectToRoom(worldState, ring, 100);
        mob.AddAffect(new Affect
        {
            Source = AffectSource.File(1), Name = "Blindness", DurationHours = 5, InvocationLevel = 10,
            Flag = Blindness.Flag
        });

        for (int i = 0; i < 500; i++)
        {
            await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);
        }

        Assert.Empty(mob.Inventory);
        Assert.Equal([ring], worldState.GetObjectsInRoom(100));

        mob.RemoveAffect(AffectSource.File(1));
        for (int i = 0; i < 500; i++)
        {
            await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);
        }

        Assert.Equal([ring], mob.Inventory);
    }

    [Fact]
    public async Task Scavenger_HasRandomChance()
    {
        // Arrange
        var (service, worldState) = CreateTestEnvironment();
        var mob = CreateMob(1, "rat", flags: new[] { "SCAVENGER" });
        AddMobToWorld(worldState, mob, 100);
        
        var obj = CreateTestObject(1, "coin", cost: 10);
        AddObjectToRoom(worldState, obj, 100);
        
        // Act - Try 200 times, scavenger should pick up item at least once (9% chance per tick)
        bool pickedUp = false;
        for (int i = 0; i < 200; i++)
        {
            await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);
            if (mob.Inventory.Any())
            {
                pickedUp = true;
                break;
            }
        }
        
        // Assert - Should have picked up item (statistically very likely in 200 tries)
        Assert.True(pickedUp, "Scavenger should pick up item with 9% chance (200 tries)");
    }

    [Fact]
    public async Task Scavenger_IgnoresEmptyRoom()
    {
        // Arrange
        var (service, worldState) = CreateTestEnvironment();
        var mob = CreateMob(1, "rat", flags: new[] { "SCAVENGER" });
        AddMobToWorld(worldState, mob, 100);
        
        // Act - Try multiple times with no objects in room
        for (int i = 0; i < 50; i++)
        {
            await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);
        }
        
        // Assert - Mob inventory should be empty
        Assert.Empty(mob.Inventory);
    }

    [Fact]
    public async Task Scavenger_StoresInInventory()
    {
        // Arrange
        var (service, worldState) = CreateTestEnvironment();
        var mob = CreateMob(1, "rat", flags: new[] { "SCAVENGER" });
        AddMobToWorld(worldState, mob, 100);
        
        var obj = CreateTestObject(1, "gold", cost: 50);
        AddObjectToRoom(worldState, obj, 100);
        
        // Act - Keep trying until object is picked up (9% chance)
        for (int i = 0; i < 200; i++)
        {
            await service.ProcessMobTickAsync(mob, 100, worldState, Unseen);
            if (mob.Inventory.Any())
            {
                break;
            }
        }
        
        // Assert - Object should be in mob inventory
        Assert.Contains(1, mob.Inventory.Select(item => item.InstanceId));
        
        // Object should NOT be in room anymore
        var roomObjects = worldState.GetObjectsInRoom(100);
        Assert.DoesNotContain(roomObjects, o => o.InstanceId == 1);
    }

    // ===== Helper Methods =====

    private (MobAiService service, WorldState worldState)
        CreateTestEnvironment(
            bool roomsWithExits = false, 
            bool lawfulRoom = false,
            bool noMobTarget = false,
            bool differentZones = false,
            Random? random = null)
    {
        var roomFlags = lawfulRoom ? RoomFlags.Lawful : RoomFlags.None;
        var targetRoomFlags = noMobTarget ? RoomFlags.NoMob : RoomFlags.None;
        
        var rooms = new Dictionary<int, RoomDefinition>
        {
            [100] = new(100, "Test Room", "A test room.", 
                roomsWithExits ? new List<ExitDefinition> { new(Direction.North, 101) } : new List<ExitDefinition>(),
                roomFlags,
                ZoneId: 1),
            [101] = new(101, "Adjacent Room", "Another room.", 
                new List<ExitDefinition>(),
                targetRoomFlags,
                ZoneId: differentZones ? 2 : 1)
        };
        var worldDef = new WorldDefinition(rooms);

        var mobDefs = new Dictionary<int, MobDefinition>();
        var objDefs = new Dictionary<int, ObjectDefinition>();
        var roomMobs = new Dictionary<int, List<MobInstance>> 
        { 
            [100] = new(),
            [101] = new()
        };
        var roomObjs = new Dictionary<int, List<ObjectInstance>>();
        var zones = new List<ZoneDefinition>();

        var worldState = new WorldState(worldDef, mobDefs, objDefs, roomMobs, roomObjs, zones);
        var game = new TestGame(worldState, random);
        _games.Add(game);
        return (game.Service<MobAiService>(), worldState);
    }

    private MobInstance CreateMob(
        int instanceId,
        string name,
        string[]? flags = null,
        int alignment = 0)
    {
        var def = new MobDefinition(
            Id: instanceId,
            Name: name,
            ShortDescription: $"a {name}",
            LongDescription: $"A {name} is here.",
            Description: $"A {name}.",
            Level: 5,
            Race: "Human",
            Class: "Warrior",
            Flags: (flags ?? Array.Empty<string>()).ToList(),
            Stats: new StatBlock(10, 10, 10, 10, 10, 10),
            Skills: new List<string>(),
            ArmorClass: 50,
            HitDice: 50,
            Alignment: alignment,
            Attacks: new List<MobAttack>(),
            Combat: null
        );

        return new MobInstance(instanceId, def)
        {
            HitPoints = 50
        };
    }

    private PlayerState CreatePlayer(
        int id,
        int roomId,
        int alignment = 0,
        Position position = Position.Standing)
    {
        return new PlayerState(id, $"Player{id}", roomId)
        {
            Alignment = alignment,
            Position = position,
            HitPoints = 100,
            MaxHitPoints = 100
        };
    }

    private static void CloseExit(WorldState worldState, int roomId, Direction direction)
    {
        // Like AddMobToWorld, set up state through the internal dictionary
        var doorStatesField = typeof(WorldState).GetField("_doorStates",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var doorStates = (Dictionary<(int, Direction), DoorState>)doorStatesField.GetValue(worldState)!;
        doorStates[(roomId, direction)] = new DoorState { IsClosed = true };
    }

    private static void AddMobToWorld(WorldState worldState, MobInstance mob, int roomId) =>
        worldState.Population.Enter(mob, roomId);

    private static void EnterGame(WorldState worldState, PlayerState player) =>
        worldState.Population.Enter(player, player.RoomId);

    private ObjectInstance CreateTestObject(int instanceId, string name, int cost)
    {
        var def = new ObjectDefinition(
            Id: instanceId,
            Name: name,
            ShortDescription: $"a {name}",
            LongDescription: $"A {name} is here.",
            Description: $"A simple {name}.",
            Type: "treasure",
            WearSlots: new List<string> { "take" },
            Flags: new List<string>(),
            Details: null,
            Values: new List<int> { 0, 0, 0, 0 },
            Weight: 1,
            Cost: cost,
            Modifiers: new List<IStatModifier>()
        );
        
        return new ObjectInstance(instanceId, def);
    }

    private void AddObjectToRoom(WorldState worldState, ObjectInstance obj, int roomId)
    {
        // Use reflection to access _roomObjects
        var roomObjectsField = typeof(WorldState).GetField("_roomObjects", 
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var roomObjects = (Dictionary<int, List<ObjectInstance>>)roomObjectsField.GetValue(worldState)!;
        
        if (!roomObjects.ContainsKey(roomId))
        {
            roomObjects[roomId] = new List<ObjectInstance>();
        }
        
        roomObjects[roomId].Add(obj);
    }
}

/// <summary>
/// Mock script engine for tests (no-op).
/// </summary>
internal class MockScriptEngine : IScriptEngine
{
    public ValueTask ExecuteAsync(ScriptHook hook, ScriptContext context, CancellationToken cancellationToken)
    {
        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// Random source that always returns the same roll (clamped to the requested range).
/// </summary>
internal sealed class FixedRandom : Random
{
    private readonly int _value;

    public FixedRandom(int value)
    {
        _value = value;
    }

    public override int Next(int minValue, int maxValue) => Math.Clamp(_value, minValue, maxValue - 1);

    public override int Next(int maxValue) => Math.Clamp(_value, 0, maxValue - 1);

    public override int Next() => _value;

    public override double NextDouble() => 0;
}

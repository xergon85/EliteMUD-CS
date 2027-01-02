using EliteMud.Application.Characters;
using EliteMud.Application.Combat;
using EliteMud.Application.Commands;
using EliteMud.Application.Session;
using EliteMud.Application.World;
using EliteMud.Data.Entities;
using EliteMud.Game;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;
using Microsoft.Extensions.Logging.Abstractions;

namespace EliteMud.Tests.Commands;

/// <summary>
/// Things that go from hand to hand, and the cursed ones that don't (docs/intents/78-give-things-and-curses.md). Thor and Runa
/// are level 1 with strength and dexterity 16, so each carries 13 things and 195 pounds. Freya and an orc, which carries 12
/// things and 115 pounds, are beside them.
/// </summary>
public sealed class GiveThingsTests : IDisposable
{
    private const int Room = 1;
    private const int SavedSword = 3000;

    private static readonly ObjectDefinition SavedSwordDefinition = Definition(SavedSword, "sword", "a long sword", 10);

    private readonly List<ObjectInstance> _floor = [];
    private readonly WorldState _world;
    private readonly TestGame _game;
    private readonly TestConnection _thor;
    private readonly TestConnection _runa;
    private readonly TestConnection _freya;
    private readonly MobInstance _orc = new(1, Mob("orc", "the orc"));
    private int _ids;

    public GiveThingsTests()
    {
        _world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition>
            {
                [Room] = new(Room, "Room", "Desc", new List<ExitDefinition>())
            }),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition> { [SavedSword] = SavedSwordDefinition },
            new Dictionary<int, List<MobInstance>> { [Room] = [_orc] },
            new Dictionary<int, List<ObjectInstance>> { [Room] = _floor },
            new List<ZoneDefinition>());
        _game = new TestGame(_world);
        _thor = _game.Connect(new PlayerState(1, "Thor", Room, level: 1, "warrior", "human", sex: Sex.Male));
        _runa = _game.Connect(new PlayerState(2, "Runa", Room, level: 1, "warrior", "human", sex: Sex.Female));
        _freya = _game.Connect(new PlayerState(3, "Freya", Room, level: 1, "warrior", "human", sex: Sex.Female));
    }

    private PlayerState Thor => _thor.Context.Player;

    private PlayerState Runa => _runa.Context.Player;

    public void Dispose()
    {
        _freya.Dispose();
        _runa.Dispose();
        _thor.Dispose();
        _game.Dispose();
    }

    // ===== Giving =====

    [Theory]
    [InlineData("give sword runa")]
    [InlineData("give sword to runa")]
    [InlineData("give SWORD Runa")]
    public async Task AGivenSword_IsRunas_AndSheCanWieldIt(string typed)
    {
        var sword = Carry(Thor, Item("sword", "a long sword"));

        await Type(typed, "You give a long sword to Runa.");

        Assert.Equal(["Thor gives a long sword to you."], _runa.Lines());
        Assert.Equal(["Thor gives a long sword to Runa."], _freya.Lines());
        Assert.Empty(Thor.Inventory);
        Assert.Equal([sword], Runa.Inventory);

        await _game.Type(_runa, "wield sword");
        Assert.Equal(["You wield a long sword."], _runa.Lines());
        Assert.Same(sword, Runa.Wielded());
    }

    [Fact]
    public async Task AGivenSword_IsStillRunas_AfterSheLogsOutAndIn()
    {
        Carry(Thor, _world.CreateObjectInstance(SavedSword)!);

        await Type("give sword runa", "You give a long sword to Runa.");

        Assert.Empty(SavedAndLoaded(Thor).Inventory);
        Assert.Equal(SavedSword, Assert.Single(SavedAndLoaded(Runa).Inventory).Definition.Id);
    }

    [Fact]
    public async Task WhatTheOrcIsGiven_IsInItsCorpse_WithWhatItHad()
    {
        var club = Carry(_orc, Item("club"));
        var sword = Carry(Thor, Item("sword", "a long sword"));

        await Type("give sword orc", "You give a long sword to the orc.");

        Assert.Equal(["Thor gives a long sword to the orc."], _runa.Lines());
        Assert.Equal(["Thor gives a long sword to the orc."], _freya.Lines());
        Assert.Empty(Thor.Inventory);
        Assert.Equal([sword, club], _orc.Inventory);
        Assert.Empty(_orc.Equipment);

        var attempt = Attack.Start(Thor, _orc, AttackRules.Standard(_world), Sight.Standard);
        _game.Service<CombatDamage>().Apply(Assert.IsType<AttackAttempt.Allowed>(attempt).Attack, 500);

        Assert.Equal([sword, club], Assert.Single(_floor).Contents);
    }

    [Fact]
    public async Task OfTwoSwords_TheNumberSaysWhich()
    {
        var longSword = Carry(Thor, Item("sword", "a long sword"));
        var shortSword = Carry(Thor, Item("sword", "a short sword"));

        await Type("give 2.sword runa", "You give a long sword to Runa.");

        Assert.Equal([shortSword], Thor.Inventory);
        Assert.Equal([longSword], Runa.Inventory);
    }

    [Fact]
    public async Task OfTwoGuards_TheNumberSaysWhich()
    {
        MobInstance[] guards = [new(10, Mob("guard", "a guard")), new(11, Mob("guard", "a guard"))];
        foreach (var guard in guards)
        {
            _world.Population.Enter(guard, Room);
        }

        var sword = Carry(Thor, Item("sword"));
        var dagger = Carry(Thor, Item("dagger"));

        await Type("give sword 2.guard", "You give a sword to a guard.");
        var second = Assert.Single(guards, guard => guard.Inventory.Contains(sword));
        await Type("give dagger guard", "You give a dagger to a guard.");

        Assert.Equal([sword], second.Inventory);
        Assert.Equal([dagger], guards.Single(guard => guard != second).Inventory);
    }

    [Fact]
    public async Task GiveAll_GivesAllButTheCursedOne_WithALineForEach()
    {
        var dagger = Carry(Thor, Item("dagger"));
        var talisman = Carry(Thor, Talisman());
        var sword = Carry(Thor, Item("sword"));

        await Type(
            "give all runa",
            "You give a sword to Runa.",
            "You can't let go of a devilish talisman!!  Yeech!",
            "You give a dagger to Runa.");

        Assert.Equal(["Thor gives a sword to you.", "Thor gives a dagger to you."], _runa.Lines());
        Assert.Equal(["Thor gives a sword to Runa.", "Thor gives a dagger to Runa."], _freya.Lines());
        Assert.Equal([talisman], Thor.Inventory);
        Assert.Equal([dagger, sword], Runa.Inventory);
    }

    [Fact]
    public async Task ABag_IsGivenWithWhatIsInIt()
    {
        var bag = Carry(Thor, Bag());
        var potion = Item("potion");
        bag.AddItem(potion);

        await Type("give bag runa", "You give a bag to Runa.");

        Assert.Equal([bag], Runa.Inventory);
        Assert.Equal([potion], bag.Contents);
    }

    [Fact]
    public void AMob_GivesWhatItCarries()
    {
        var club = Carry(_orc, Item("club"));

        _game.Run<GiveCommand>(_orc, "club runa");

        Assert.Equal(["The orc gives a club to you."], _runa.Lines());
        Assert.Empty(_orc.Inventory);
        Assert.Equal([club], Runa.Inventory);
    }

    // ===== Room for it =====

    [Fact]
    public async Task WithRoomForOne_RunaGetsOne_AndThorReadsOfEachOfTheRest()
    {
        CarryPebbles(Runa, 12);
        for (var swords = 0; swords < 3; swords++)
        {
            Carry(Thor, Item("sword"));
        }

        await Type(
            "give all.sword runa",
            "You give a sword to Runa.", "Runa seems to have her hands full.", "Runa seems to have her hands full.");

        Assert.Equal((2, 13), (Thor.Inventory.Count, Runa.Inventory.Count));
        Assert.Equal(["Thor gives a sword to you."], _runa.Lines());
        Assert.Equal(["Thor gives a sword to Runa."], _freya.Lines());
    }

    /// <summary>She has room for 5 pounds.</summary>
    [Fact]
    public async Task WhatIsTooHeavyForRuna_IsRefused_AndTheLighterIsnt()
    {
        Carry(Runa, Item("stone", weight: 190));
        var dagger = Carry(Thor, Item("dagger", weight: 5));
        var anvil = Carry(Thor, Item("anvil", "an anvil", weight: 6));

        await Type("give all runa", "She can't carry that much weight.", "You give a dagger to Runa.");

        Assert.Equal([anvil], Thor.Inventory);
        Assert.Contains(dagger, Runa.Inventory);
        Assert.Equal(["Thor gives a dagger to you."], _runa.Lines());
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(5, false)]
    public async Task ABag_IsAsHeavyAsWhatIsInIt(int stoneWeighs, bool given)
    {
        Carry(Runa, Item("stone", weight: 190));
        var bag = Carry(Thor, Bag());
        bag.AddItem(Item("stone", weight: stoneWeighs));

        await Type("give bag runa", given ? "You give a bag to Runa." : "She can't carry that much weight.");

        Assert.Equal(given, Runa.Inventory.Contains(bag));
        Assert.Equal(!given, Thor.Inventory.Contains(bag));
        Assert.Single(bag.Contents);
    }

    [Fact]
    public async Task TheOrc_RefusesAsRunaDoes()
    {
        var anvil = Carry(Thor, Item("anvil", "an anvil", weight: 116));

        await Type("give anvil orc", "It can't carry that much weight.");
        CarryPebbles(_orc, 12);
        await Type("give anvil orc", "The orc seems to have its hands full.");

        Assert.Equal([anvil], Thor.Inventory);
        Assert.Equal(12, _orc.Inventory.Count);
        Assert.Empty(_runa.Lines());
        Assert.Empty(_freya.Lines());
    }

    /// <summary>All three are against it at first, and then one less each time.</summary>
    [Fact]
    public async Task TheCurse_ThenHowMany_ThenHowHeavy()
    {
        CarryPebbles(Runa, 13);
        Carry(Thor, Item("anvil", "an anvil", weight: 1000, flags: ["NoDrop"]));
        Carry(Thor, Item("statue", weight: 1000));

        await Type("give anvil runa", "You can't let go of an anvil!!  Yeech!");
        await Type("give statue runa", "Runa seems to have her hands full.");
        Assert.True(Runa.RemoveFromInventory(Runa.Inventory[0]));
        await Type("give statue runa", "She can't carry that much weight.");

        Assert.Equal(2, Thor.Inventory.Count);
        Assert.Empty(_runa.Lines());
        Assert.Empty(_freya.Lines());
    }

    // ===== Refused =====

    /// <summary>He has one sword in his hands, a potion in a bag and a helmet on. Nothing moves, and nobody else reads.</summary>
    [Theory]
    [InlineData("give dagger runa", "You don't seem to have a dagger.")]
    [InlineData("give axe runa", "You don't seem to have an axe.")]
    [InlineData("give 2.sword runa", "You don't seem to have a 2.sword.")]
    [InlineData("give 0.sword runa", "You don't seem to have a 0.sword.")]
    [InlineData("give all.dagger runa", "You don't seem to have any daggers.")]
    [InlineData("give all. runa", "All of what?")]
    [InlineData("give helmet runa", "You don't seem to have a helmet.")]
    [InlineData("give potion runa", "You don't seem to have a potion.")]
    [InlineData("give coins runa", "You don't seem to have a coins.")]
    [InlineData("give 2 sword runa", "You can't give a number of things yet.")]
    [InlineData("give sword thor", "What's the point of that?")]
    [InlineData("give sword bob", "No-one by that name here.")]
    [InlineData("give dagger bob", "No-one by that name here.")]
    public async Task WhatIsRefused_MovesNothing(string typed, string read)
    {
        var sword = Carry(Thor, Item("sword"));
        var bag = Carry(Thor, Bag());
        bag.AddItem(Item("potion"));
        Assert.True(Thor.Equip(Item("helmet"), EquipmentSlot.Head));

        await Type(typed, read);

        Assert.Equal([bag, sword], Thor.Inventory);
        Assert.Single(bag.Contents);
        Assert.Single(Thor.Equipment);
        Assert.Empty(Runa.Inventory);
        Assert.Empty(_runa.Lines());
        Assert.Empty(_freya.Lines());
    }

    [Fact]
    public async Task WithEmptyHands_ThereIsNothingToGiveOrDrop()
    {
        await Type("give all runa", "You don't seem to be holding anything.");
        await Type("give sword runa", "You don't seem to have a sword.");
        await Type("give all.sword runa", "You don't seem to have any swords.");
        await Type("drop all", "You don't seem to be carrying anything.");

        Assert.Empty(_runa.Lines());
        Assert.Empty(_freya.Lines());
    }

    // ===== Blind =====

    [Fact]
    public async Task BlindThor_FindsNobodyToGiveTo()
    {
        var sword = Carry(Thor, Item("sword"));
        Blind(Thor);

        await Type("give sword runa", "No-one by that name here.");
        await Type("give sword orc", "No-one by that name here.");

        Assert.Equal([sword], Thor.Inventory);
    }

    [Fact]
    public async Task BlindRuna_ReadsOfSomeoneAndSomething_AndNothingOfWhatTheOrcIsGiven()
    {
        Carry(Thor, Item("sword"));
        Carry(Thor, Item("dagger"));
        Blind(Runa);

        await Type("give sword runa", "You give a sword to Runa.");
        Assert.Equal(["Someone gives something to you."], _runa.Lines());

        await Type("give dagger orc", "You give a dagger to the orc.");
        Assert.Empty(_runa.Lines());
    }

    // ===== Dropping =====

    [Theory]
    [InlineData("drop", "What do you want to drop?")]
    [InlineData("drop all.", "What do you want to drop all of?")]
    [InlineData("drop sword", "You don't seem to have a sword.")]
    [InlineData("drop axe", "You don't seem to have an axe.")]
    [InlineData("drop 0.sword", "You don't seem to have a 0.sword.")]
    [InlineData("drop x.sword", "You don't seem to have a x.sword.")]
    [InlineData("drop all.sword", "You don't seem to have any swords.")]
    [InlineData("drop talisman", "You cannot drop a devilish talisman, it must be CURSED!")]
    [InlineData("drop all.talisman", "You cannot drop a devilish talisman, it must be CURSED!")]
    [InlineData("drop all", "You cannot drop a devilish talisman, it must be CURSED!")]
    public async Task WhatIsntDropped_StaysWithThor_AndNobodyElseReadsOfIt(string typed, string read)
    {
        var talisman = Carry(Thor, Talisman());

        await Type(typed, read);

        Assert.Equal([talisman], Thor.Inventory);
        Assert.Empty(_floor);
        Assert.Empty(_runa.Lines());
    }

    [Fact]
    public async Task DropAll_DropsAllButTheCursedOne()
    {
        var dagger = Carry(Thor, Item("dagger"));
        var talisman = Carry(Thor, Talisman());
        var sword = Carry(Thor, Item("sword"));

        await Type(
            "drop all",
            "You drop a sword.", "You cannot drop a devilish talisman, it must be CURSED!", "You drop a dagger.");

        Assert.Equal([talisman], Thor.Inventory);
        Assert.Equal([dagger, sword], _floor);
        Assert.Equal(["Thor drops a sword.", "Thor drops a dagger."], _runa.Lines());
    }

    // ===== The curse =====

    [Theory]
    [InlineData(true, "NoDrop")]
    [InlineData(true, "Evil", "nodrop")]
    [InlineData(false, "Evil", "NoSweep")]
    [InlineData(false)]
    public void WhetherItIsCursed_IsInItsFlags_InAnyCase(bool cursed, params string[] flags) =>
        Assert.Equal(cursed, Item("thing", flags: flags).Definition.IsCursed);

    [Fact]
    public void TheZoneFiles_HaveCursedThingsThatCanBePickedUp() =>
        Assert.Contains(
            RealWorld.State.ObjectDefinitions.Values, thing => thing is { IsCursed: true, CanBeTaken: true });

    [Fact]
    public async Task ACursedThing_CanBeTakenWornTakenOffAndPutInABag_AndTheBagCanBeGiven()
    {
        var talisman = Talisman();
        _floor.Add(talisman);
        var bag = Carry(Thor, Bag());

        await Type("get talisman", "You get a devilish talisman.");
        await _game.Type(_thor, "wear talisman");
        Assert.Contains(talisman, Thor.Equipment.Values);
        await _game.Type(_thor, "remove talisman");
        Assert.Contains(talisman, Thor.Inventory);
        _thor.Lines();
        await Type("put talisman bag", "You put a devilish talisman in a bag.");
        await Type("give bag runa", "You give a bag to Runa.");

        Assert.Equal([bag], Runa.Inventory);
        Assert.Equal([talisman], bag.Contents);
    }

    [Fact]
    public async Task ABagWithACursedThingInIt_IsDropped()
    {
        var bag = Carry(Thor, Bag());
        bag.AddItem(Talisman());

        await Type("drop bag", "You drop a bag.");

        Assert.Equal([bag], _floor);
        Assert.Single(bag.Contents);
    }

    [Fact]
    public void WhenThorDies_TheCursedThingIsInHisCorpse()
    {
        var talisman = Carry(Thor, Talisman());

        Assert.Equal([talisman], _world.CreatePlayerCorpse(Thor, Room).Contents);
        Assert.Empty(Thor.Inventory);
    }

    // ===== Helpers =====

    private async Task Type(string typed, params string[] read)
    {
        await _game.Type(_thor, typed);
        Assert.Equal(read, _thor.Lines());
    }

    /// <summary>What a new login gives them, from what is saved of them now.</summary>
    private PlayerState SavedAndLoaded(PlayerState player)
    {
        var character = new Character
        {
            AccountId = 1, Name = player.Name, Race = "human", CharacterClass = "warrior", Sex = "Neutral", Level = 1,
            RoomId = Room, HitPoints = 20, MaxHitPoints = 20, Mana = 100, MaxMana = 100, Movement = 100, MaxMovement = 100,
            CreatedAt = DateTime.UtcNow
        };
        CharacterMapper.UpdateCharacterFromPlayerState(character, player);
        return CharacterMapper.ToPlayerState(character, _world, TestAffects.Definitions, NullLogger.Instance);
    }

    private static void Blind(PlayerState who) => who.AddAffect(new Affect
    {
        Source = AffectSource.File(1), Name = "Blindness", DurationHours = 5, InvocationLevel = 10, Flag = Blindness.Flag
    });

    private static ObjectInstance Carry(ICombatant who, ObjectInstance thing)
    {
        who.AddToInventory(thing);
        return thing;
    }

    /// <summary>They weigh nothing.</summary>
    private void CarryPebbles(ICombatant who, int count)
    {
        for (var pebbles = 0; pebbles < count; pebbles++)
        {
            Carry(who, Item("pebble", weight: 0));
        }
    }

    private ObjectInstance Talisman() => Item("talisman", "a devilish talisman", flags: ["Evil", "NoDrop"]);

    private ObjectInstance Item(
        string keyword, string? shortDescription = null, int weight = 1, params string[] flags)
    {
        var id = ++_ids;
        return new ObjectInstance(id, Definition(id, keyword, shortDescription ?? $"a {keyword}", weight, flags));
    }

    /// <summary>Open, and weighs 1 by itself.</summary>
    private ObjectInstance Bag()
    {
        var id = ++_ids;
        return new ObjectInstance(id, Definition(id, "bag", "a bag", 1) with
        {
            Type = "container",
            WearSlots = ["Take"],
            Details = new ObjectDetails { Container = new ObjectContainer(1000, new List<string>(), 0, 0, 0, 0) }
        });
    }

    private static ObjectDefinition Definition(
        int id, string keyword, string shortDescription, int weight, params string[] flags) => new(
        id, keyword, shortDescription, "Something lies here.", "Desc", "Other", ["Take", "Head", "Wield"], flags, null, [],
        weight, 10, []);

    private static MobDefinition Mob(string name, string shortDescription) => new(
        100, name, shortDescription, "Someone is here.", "Desc", 5, "Animal", "None", new List<string>(),
        new StatBlock(10, 10, 10, 10, 10, 10), new List<string>(), 100, 40, 0, new List<MobAttack>(), null);
}

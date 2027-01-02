using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Commands;

/// <summary>
/// What Thor reads when there is no room for more (docs/intents/77-how-much-you-can-carry.md). He is level 1 with strength
/// and dexterity 16, so he carries 13 things and 195 pounds. Runa stands beside him.
/// </summary>
public sealed class CarryingTests : IDisposable
{
    private const int Room = 1;

    private readonly List<ObjectInstance> _floor = [];
    private readonly WorldState _world;
    private readonly TestGame _game;
    private readonly TestConnection _thor;
    private readonly TestConnection _runa;
    private int _ids;

    public CarryingTests()
    {
        _world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition>
            {
                [Room] = new(Room, "Room", "Desc", new List<ExitDefinition>())
            }),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            new Dictionary<int, List<MobInstance>> { [Room] = new() },
            new Dictionary<int, List<ObjectInstance>> { [Room] = _floor },
            new List<ZoneDefinition>());
        _game = new TestGame(_world);
        _thor = _game.Connect(new PlayerState(1, "Thor", Room, level: 1, "warrior", "human", sex: Sex.Male));
        _runa = _game.Connect(new PlayerState(2, "Runa", Room, level: 1, "warrior", "human", sex: Sex.Female));
    }

    private PlayerState Thor => _thor.Context.Player;

    public void Dispose()
    {
        _runa.Dispose();
        _thor.Dispose();
        _game.Dispose();
    }

    // ===== How many =====

    [Fact]
    public async Task TheThirteenthThing_IsTaken_AndTheFourteenthIsnt()
    {
        CarryPebbles(12);
        OnFloor(Item("dagger"));
        var sword = OnFloor(Item("sword"));

        await Type("get dagger", "You get a dagger.");
        Assert.Equal(["Thor gets a dagger."], _runa.Lines());

        foreach (var typed in new[] { "get sword", "get all", "get", "get sword bag" })
        {
            await Type(typed, "Your arms are already full!");
        }

        Assert.Equal([sword], _floor);
        Assert.Equal(13, Thor.Inventory.Count);
        Assert.Empty(_runa.Lines());
    }

    [Fact]
    public async Task GetAll_WithRoomForTwo_TakesTwo_AndSaysSoOfEachOfTheRest()
    {
        CarryPebbles(11);
        for (var daggers = 0; daggers < 4; daggers++)
        {
            OnFloor(Item("dagger"));
        }

        await Type(
            "get all",
            "You get a dagger.", "You get a dagger.",
            "A dagger: You can't carry that many items.", "A dagger: You can't carry that many items.");

        Assert.Equal(2, _floor.Count);
        Assert.Equal(["Thor gets a dagger.", "Thor gets a dagger."], _runa.Lines());
    }

    [Fact]
    public async Task WhatIsWorn_DoesntCount()
    {
        foreach (var slot in Enum.GetValues<EquipmentSlot>().Take(10))
        {
            Assert.True(Thor.Equip(Item("armor", weight: 100), slot));
        }

        CarryPebbles(12);
        OnFloor(Item("dagger"));
        OnFloor(Item("sword"));

        await Type("get dagger", "You get a dagger.");
        await Type("get sword", "Your arms are already full!");
    }

    // ===== How heavy, and if it can be taken =====

    [Theory]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public async Task HeCarries195Pounds_AndNot196(int chestWeighs, bool taken)
    {
        Carry(Item("stone", weight: 95));
        OnFloor(Item("chest", "an iron bound chest", chestWeighs));

        await Type(
            "get chest",
            taken ? "You get an iron bound chest." : "An iron bound chest: You can't carry that much weight.");

        Assert.Equal(taken ? 0 : 1, _floor.Count);
        Assert.Equal(taken ? 1 : 0, _runa.Lines().Count);
    }

    /// <summary>A chest that is light by itself, with an anvil in it.</summary>
    [Fact]
    public async Task WhatIsInTheChest_CountsToo()
    {
        OnFloor(Bag("chest")).AddItem(Item("anvil", "an anvil", weight: 195));

        await Type("get chest", "A chest: You can't carry that much weight.");
    }

    [Theory]
    [InlineData(12, 1000, "A statue: You can't carry that many items.")]
    [InlineData(11, 1000, "A statue: You can't carry that much weight.")]
    [InlineData(11, 1, "A statue: You can't take that!")]
    public async Task HowMany_ThenHowHeavy_ThenIfItCanBeTaken(int pebbles, int weight, string read)
    {
        CarryPebbles(pebbles);
        OnFloor(Item("dagger"));
        var statue = OnFloor(Statue(weight));

        await Type("get all", "You get a dagger.", read);

        Assert.Equal([statue], _floor);
        Assert.Equal(["Thor gets a dagger."], _runa.Lines());
    }

    [Fact]
    public async Task AStatue_CantBeTaken()
    {
        OnFloor(Statue());

        await Type("get statue", "A statue: You can't take that!");

        Assert.Single(_floor);
        Assert.Empty(_runa.Lines());
    }

    /// <summary>When it comes off he has more than he can carry. He keeps it, and can take nothing more.</summary>
    [Fact]
    public async Task ARingThatGivesStrength_LetsHimCarryMore_WhileHeWearsIt()
    {
        var ring = new ObjectInstance(
            ++_ids, Item("ring").Definition with { Modifiers = [new StatModifier<Strength>(2)] });
        Assert.True(Thor.Equip(ring, EquipmentSlot.FingerRight));
        var stone = Carry(Item("stone", weight: 195));
        var anvil = OnFloor(Item("anvil", "an anvil", weight: 60));
        OnFloor(Item("dagger"));
        OnFloor(Pile(55));

        await Type("get anvil", "You get an anvil.");
        await Type("remove ring", "You stop using a ring.");
        Assert.Equal([ring, anvil, stone], Thor.Inventory);

        await Type("get dagger", "A dagger: You can't carry that much weight.");
        await Type("get coins", "A small pile of gold coins: You can't carry that much weight.");
        Assert.Equal([ring, anvil, stone], Thor.Inventory);
    }

    // ===== From a bag =====

    [Fact]
    public async Task GetAllBag_FromABagHeCarries_TakesWhatHisHandsHaveRoomFor()
    {
        CarryPebbles(11);
        var bag = Carry(Bag());
        for (var daggers = 0; daggers < 3; daggers++)
        {
            bag.AddItem(Item("dagger"));
        }

        await Type(
            "get all bag",
            "You get a dagger from a bag.",
            "A dagger: You can't carry anymore items in your hands.",
            "A dagger: You can't carry anymore items in your hands.");

        Assert.Equal(2, bag.Contents.Count);
        Assert.Equal(["Thor gets a dagger from a bag."], _runa.Lines());
    }

    [Theory]
    [InlineData(true, "You get a potion from a bag.")]
    [InlineData(false, "A potion: You can't carry that much weight.")]
    public async Task AtHisLimitOfWeight_HeOnlyGetsThePotionFromABagHeCarries(bool carried, string read)
    {
        var bag = Bag();
        bag.AddItem(Item("potion"));
        if (carried)
        {
            Carry(bag);
        }
        else
        {
            OnFloor(bag);
        }

        Carry(Item("stone", weight: carried ? 193 : 195));
        await ReadsInScore(carried ? 2 : 1, 195);

        await Type("get potion bag", read);

        Assert.Equal(carried ? 0 : 1, bag.Contents.Count);
    }

    [Fact]
    public async Task ABagInAChest_OnlyFitsWithWhatIsInIt()
    {
        var chest = OnFloor(Bag("chest", capacity: 50));
        var bag = Carry(Bag());
        bag.AddItem(Item("stone", weight: 49));

        await Type("put bag chest", "A bag won't fit in a chest.");

        bag.RemoveItem(bag.Contents[0]);
        bag.AddItem(Item("stone", weight: 48));
        await Type("put bag chest", "You put a bag in a chest.");
        Assert.Equal(50, chest.Weight);
    }

    // ===== score =====

    [Fact]
    public async Task Score_CountsABagAsOneThing_AndWeighsWhatIsInIt()
    {
        var bag = Carry(Bag());
        for (var potions = 0; potions < 20; potions++)
        {
            bag.AddItem(Item("potion"));
        }

        await ReadsInScore(1, 21);

        var pouch = Bag("pouch");
        pouch.AddItem(Item("stone", weight: 8));
        bag.AddItem(pouch);
        Carry(Item("dagger", weight: 10));
        Thor.Purse.Hold(1_000_000);

        await ReadsInScore(2, 40);
    }

    // ===== remove =====

    [Fact]
    public async Task Remove_WithFullHands_LeavesItOn()
    {
        CarryPebbles(13);
        var helmet = Item("helmet", "a bronze helmet");
        Thor.Equip(helmet, EquipmentSlot.Head);

        await Type("remove helmet", "A bronze helmet: you can't carry that many items!");

        Assert.Equal([helmet], Thor.Equipment.Values);
        Assert.Empty(_runa.Lines());
    }

    [Fact]
    public async Task RemoveAll_WithRoomForOne_TakesOneOff()
    {
        CarryPebbles(12);
        var helmet = Item("helmet");
        var boots = Item("boots", "leather boots");
        var cloak = Item("cloak");
        Thor.Equip(helmet, EquipmentSlot.Head);
        Thor.Equip(boots, EquipmentSlot.Feet);
        Thor.Equip(cloak, EquipmentSlot.About);

        await Type(
            "remove all",
            "You stop using a helmet.",
            "Leather boots: you can't carry that many items!",
            "A cloak: you can't carry that many items!");

        Assert.Contains(helmet, Thor.Inventory);
        Assert.Equal(new HashSet<ObjectInstance> { boots, cloak }, Thor.Equipment.Values.ToHashSet());
        Assert.Equal(["Thor stops using a helmet."], _runa.Lines());
    }

    // ===== When get all gets nothing =====

    [Fact]
    public async Task GetAll_ThatGetsNothing_SaysSoLast()
    {
        OnFloor(Statue());

        await Type(
            "get all", "A statue: You can't take that!", "There doesn't seem to be anything you can get here.");
        await Type("get all.statue", "A statue: You can't take that!");
        Assert.Empty(_runa.Lines());
    }

    [Fact]
    public async Task GetAllCorpse_ThatGetsNothing_SaysSoLast()
    {
        CorpseOfFreya(Item("anvil", "an anvil", weight: 196));

        await Type(
            "get all corpse",
            "An anvil: You can't carry that much weight.",
            "The corpse of Freya doesn't contain anything you can get.");
        await Type("get all.anvil corpse", "An anvil: You can't carry that much weight.");
        Assert.Empty(_runa.Lines());
        Assert.Empty(Looted());
    }

    // ===== Corpses =====

    [Fact]
    public async Task ACorpse_Weighs100_AndWhatIsInIt()
    {
        var corpse = CorpseOfFreya(Item("dagger", weight: 10), Item("stone", weight: 20));
        Assert.Equal(130, corpse.Weight);

        await _game.Type(_thor, "get all corpse");

        Assert.Empty(corpse.Contents);
        Assert.Equal(100, corpse.Weight);
    }

    [Fact]
    public void AMobsCorpse_Weighs100_AndWhatItWoreAndCarried()
    {
        var mob = new MobInstance(++_ids, RealWorld.State.MobDefinitions[544]);
        mob.Equip(Item("helmet", weight: 5), EquipmentSlot.Head);
        mob.AddToInventory(Item("dagger", weight: 10));

        Assert.Equal(115, _world.CreateMobCorpse(mob, Room).Weight);
    }

    [Fact]
    public async Task LootingAPlayersCorpse_IsLogged_AlsoWhenSomeOfItIsRefused()
    {
        CorpseOfFreya(Item("anvil", "an anvil", weight: 196), Item("dagger"));

        await _game.Type(_thor, "get all corpse");

        Assert.Equal(
            ["An anvil: You can't carry that much weight.", "You get a dagger from the corpse of Freya."],
            _thor.Lines().Order(StringComparer.Ordinal));
        Assert.Equal(["[LOOT] Thor looting the corpse of Freya."], Looted());
    }

    /// <summary>A name that his own is a part of is somebody else's.</summary>
    [Theory]
    [InlineData("Thorin", "[LOOT] Thor looting the corpse of Thorin.")]
    [InlineData("Mathor", "[LOOT] Thor looting the corpse of Mathor.")]
    [InlineData("Thor")]
    public async Task OnlyHisOwnCorpse_IsNoLooting(string name, params string[] logged)
    {
        CorpseOf(name, Item("dagger"));

        await Type("get all corpse", $"You get a dagger from the corpse of {name}.");

        Assert.Equal(logged, Looted());
    }

    // ===== Coins =====

    [Fact]
    public async Task Coins_NeedRoomInHisHands_UntilHeHasThem()
    {
        CarryPebbles(13);
        var pile = OnFloor(Pile(55));

        await Type("get coins", "Your arms are already full!");
        Assert.Equal([pile], _floor);
        Assert.Equal(0, Thor.Purse.Coins);

        await _game.Type(_thor, "drop 2.pebble");
        _thor.Lines();
        await Type("get coins", "You get 55 gold coins.");
        Assert.Equal(12, Thor.Inventory.Count);
    }

    [Fact]
    public async Task GetAll_ThatFillsHisHands_LeavesTheCoinsAfterIt()
    {
        CarryPebbles(12);
        OnFloor(Item("dagger"));
        var pile = OnFloor(Pile(55));

        await Type("get all", "You get a dagger.", "A small pile of gold coins: You can't carry that many items.");

        Assert.Equal([pile], _floor);
        Assert.Equal(0, Thor.Purse.Coins);
    }

    // ===== Helpers =====

    private async Task Type(string typed, params string[] read)
    {
        await _game.Type(_thor, typed);
        Assert.Equal(read, _thor.Lines());
    }

    private async Task ReadsInScore(int items, int pounds)
    {
        await _game.Type(_thor, "score");
        Assert.Contains(
            $"You are carrying {items} item{(items > 1 ? "s" : "")} with the total weight of {pounds} pounds.", _thor.Lines());
    }

    private IEnumerable<string> Looted() =>
        _game.Log.GetSnapshot().Select(record => record.Message).Where(message => message.StartsWith("[LOOT]"));

    private ObjectInstance CorpseOfFreya(params ObjectInstance[] carried) => CorpseOf("Freya", carried);

    private ObjectInstance CorpseOf(string name, params ObjectInstance[] carried)
    {
        var dead = new PlayerState(3, name, Room);
        foreach (var thing in carried)
        {
            dead.AddToInventory(thing);
        }

        return _world.CreatePlayerCorpse(dead, Room);
    }

    /// <summary>They weigh nothing.</summary>
    private void CarryPebbles(int count)
    {
        for (var pebbles = 0; pebbles < count; pebbles++)
        {
            Carry(Item("pebble", weight: 0));
        }
    }

    private ObjectInstance Carry(ObjectInstance thing)
    {
        Thor.AddToInventory(thing);
        return thing;
    }

    private ObjectInstance OnFloor(ObjectInstance thing)
    {
        _floor.Add(thing);
        return thing;
    }

    private ObjectInstance Pile(int amount) => new(++_ids, Coins.Pile(amount, Random.Shared));

    private ObjectInstance Statue(int weight = 1) =>
        new(++_ids, Item("statue", weight: weight).Definition with { WearSlots = [] });

    private ObjectInstance Item(string keyword, string? shortDescription = null, int weight = 1) =>
        new(++_ids, new ObjectDefinition(
            _ids, keyword, shortDescription ?? $"a {keyword}", "Something lies here.", "Desc", "Other", ["Take"], [], null, [],
            weight, 10, []));

    /// <summary>Open, and weighs 1 by itself.</summary>
    private ObjectInstance Bag(string keyword = "bag", int capacity = 1000) => new(++_ids, new ObjectDefinition(
        _ids, keyword, $"a {keyword}", "A bag lies here.", "Desc", "container", ["Take"], [],
        new ObjectDetails { Container = new ObjectContainer(capacity, new List<string>(), 0, 0, 0, 0) }, [], 1, 10, []));
}

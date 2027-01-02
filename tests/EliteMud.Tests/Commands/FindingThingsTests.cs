using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Commands;

/// <summary>The commands that take a thing find it in the same way (docs/intents/72-one-place-finds-things.md).</summary>
public sealed class FindingThingsTests : IDisposable
{
    private const int Room = 1;
    private const int KeyId = 500;

    private readonly List<ObjectInstance> _floor = [];
    private readonly WorldState _world;
    private readonly TestGame _game;
    private readonly TestConnection _thor;
    private int _ids;

    public FindingThingsTests()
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
        _thor = _game.Connect(new PlayerState(1, "Thor", Room, level: 10, "warrior", "human", sex: Sex.Male));
    }

    private PlayerState Thor => _thor.Context.Player;

    private IReadOnlyList<ObjectInstance> OnTheFloor => _world.GetObjectsInRoom(Room);

    public void Dispose()
    {
        _thor.Dispose();
        _game.Dispose();
    }

    // ===== 1 and 2. A number, and all =====

    [Fact]
    public async Task Get_FromTheFloor_TakesTheSecond_OrAll()
    {
        var first = OnFloor(Item("sword", "a long sword"));
        var dagger = OnFloor(Item("dagger", "a dagger"));
        var second = OnFloor(Item("sword", "a short sword"));

        await Type("get 3.sword", "You don't see a 3.sword here.");
        await Type("get 2.sword", "You get a short sword.");
        Assert.Equal([second], Thor.Inventory);

        await Type("drop sword", "You drop a short sword.");
        await Type("get all.sword", "You get a short sword.", "You get a long sword.");
        Assert.Equal([first, second], Thor.Inventory);
        Assert.Equal([dagger], OnTheFloor);

        await Type("get all.sword", "You don't see any swords here.");
    }

    [Fact]
    public async Task Drop_TakesTheSecond_OrAll()
    {
        var first = Carry(Item("sword", "a long sword"));
        var stone = Carry(Item("stone", "a stone"));
        var second = Carry(Item("sword", "a short sword"));

        await Type("drop 3.sword", "You don't seem to have a 3.sword.");
        await Type("drop 2.sword", "You drop a long sword.");
        Assert.Equal([second, stone], Thor.Inventory);

        await Type("get sword", "You get a long sword.");
        await Type("drop all.sword", "You drop a long sword.", "You drop a short sword.");
        Assert.Equal([stone], Thor.Inventory);
        Assert.Equal([second, first], OnTheFloor);

        await Type("drop all.sword", "You don't seem to have any swords.");
        await Type("drop all", "You drop a stone.");
        await Type("drop all", "You don't seem to be carrying anything.");
    }

    [Fact]
    public async Task PutAndGet_WithABag_TakeTheSecond_OrAll()
    {
        var bag = Carry(Bag("a bag"));
        var first = Carry(Item("sword", "a long sword"));
        var second = Carry(Item("sword", "a short sword"));

        await Type("put 2.sword bag", "You put a long sword in a bag.");
        Assert.Equal([first], bag.Contents);

        await Type("put all.sword bag", "You put a short sword in a bag.");
        Assert.Equal([second, first], bag.Contents);

        await Type("get 2.sword bag", "You get a long sword from a bag.");
        Assert.Equal([first, bag], Thor.Inventory);

        await Type("put sword bag", "You put a long sword in a bag.");
        await Type(
            "get all.sword bag", "You get a long sword from a bag.", "You get a short sword from a bag.");
        Assert.Empty(bag.Contents);

        await Type("get all bag", "A bag doesn't contain anything you can get.");
        await Type("get sword bag", "There doesn't seem to be a sword in a bag.");
        await Type("get all.sword bag", "You can't find any swords in a bag.");
    }

    [Fact]
    public async Task Remove_TakesTheSecond_OrAll()
    {
        var first = Item("ring", "a gold ring", "Finger");
        var second = Item("ring", "a silver ring", "Finger");
        Thor.Equip(first, EquipmentSlot.FingerRight);
        Thor.Equip(second, EquipmentSlot.FingerLeft);

        await Type("remove 2.ring");
        Assert.Equal([second], Thor.Inventory);
        Assert.Equal([first], Thor.Equipment.Values);

        await Type("wear ring");
        await Type("remove all.ring");
        Assert.Empty(Thor.Equipment);
        Assert.Equal(2, Thor.Inventory.Count);

        await Type("remove all.ring", "You're not wearing any ring.");
        await Type("remove ring", "You're not wearing that.");
    }

    // ===== 3 to 5. Which bag =====

    [Theory]
    [InlineData("bag", 0)]
    [InlineData("2.bag", 2)]
    public async Task EveryCommand_FindsTheSameBag(string word, int expected)
    {
        ObjectInstance[] bags = [Carry(Bag("a red bag")), OnFloor(Bag("a blue bag")), OnFloor(Bag("a green bag"))];
        Carry(Key());
        var stone = Carry(Item("stone", "a stone"));
        var bag = bags[expected];

        await Type($"close {word}");
        Assert.Equal([bag], bags.Where(one => one.IsClosed));
        await Type($"lock {word}");
        Assert.Equal([bag], bags.Where(one => one.IsLocked));
        await Type($"unlock {word}");
        Assert.DoesNotContain(bags, one => one.IsLocked);
        await Type($"open {word}");
        Assert.DoesNotContain(bags, one => one.IsClosed);

        await Type($"put stone {word}");
        Assert.Equal([stone], bag.Contents);
        await _game.Type(_thor, $"look in {word}");
        Assert.Equal(
            [expected == 0 ? "bag (carried) :" : "bag (here) :", "     a stone"], _thor.Lines());
        await Type($"get stone {word}");
        Assert.Contains(stone, Thor.Inventory);
    }

    [Theory]
    [InlineData("open pouch", "I see no pouch here.")]
    [InlineData("close pouch", "I see no pouch here.")]
    [InlineData("lock pouch", "I see no pouch here.")]
    [InlineData("unlock pouch", "I see no pouch here.")]
    [InlineData("look in pouch", "You don't see a pouch here.")]
    [InlineData("put stone pouch", "You don't see a pouch here.")]
    [InlineData("get coin pouch", "You don't have a pouch.")]
    [InlineData("get coin all.pouch", "You can't seem to find any pouchs here.")]
    public async Task APouchInsideABag_IsntFound(string typed, string read)
    {
        var bag = Carry(Bag("a bag"));
        var pouch = Bag("a pouch", "pouch");
        pouch.AddItem(Item("coin", "a coin"));
        bag.AddItem(pouch);
        Carry(Item("stone", "a stone"));

        await Type(typed, read);

        Assert.Single(pouch.Contents);
        Assert.False(pouch.IsClosed);
    }

    // ===== 6 and 7. Every bag, and corpses =====

    [Theory]
    [InlineData("all.potion", 3, "You get a red potion from a bag.", "You get a green potion from a bag.",
        "You get a blue potion from a sack.")]
    [InlineData("potion", 2, "You get a red potion from a bag.", "You get a blue potion from a sack.")]
    [InlineData("2.potion", 1, "You get a green potion from a bag.", "There doesn't seem to be a 2.potion in a sack.")]
    public async Task Get_FromEveryBag_TakesWhatIsNamedInEach_CarriedFirst(string typed, int taken, params string[] read)
    {
        var onFloor = OnFloor(Bag("a sack"));
        onFloor.AddItem(Item("potion", "a blue potion"));
        var carried = Carry(Bag("a bag"));
        carried.AddItem(Item("potion", "a green potion"));
        carried.AddItem(Item("coin", "a coin"));
        carried.AddItem(Item("potion", "a red potion"));
        var closed = Carry(Bag("a closed bag"));
        closed.AddItem(Item("potion", "a black potion"));
        closed.AddItem(Item("potion", "a white potion"));
        closed.IsClosed = true;

        await Type($"get {typed} all.bag", ["A closed bag is closed.", .. read]);

        Assert.Equal(2, closed.Contents.Count);
        Assert.Equal(2 + taken, Thor.Inventory.Count);
    }

    [Theory]
    [InlineData("get sword all.bag", "There doesn't seem to be a sword in a bag.")]
    [InlineData("get x.potion all.bag", "You can't find any x.potion in the bags.")]
    [InlineData("get potion all.sack", "You can't seem to find any sacks here.")]
    [InlineData("get potion all", "You don't have an all.")]
    public async Task Get_FromEveryBag_SaysWhenThereIsNothing(string typed, string read)
    {
        Carry(Bag("a bag")).AddItem(Item("potion", "a potion"));

        await Type(typed, read);

        Assert.Single(Thor.Inventory);
    }

    [Theory]
    [InlineData("get all all.corpse", true)]
    [InlineData("get coin all.corpse", true)]
    [InlineData("get all corpse", true)]
    [InlineData("get coin corpse", false)]
    public async Task LootingAPlayersCorpse_IsLogged_AsBefore(string typed, bool logged)
    {
        var runa = new PlayerState(2, "Runa", Room);
        var coin = Item("coin", "a coin");
        runa.AddToInventory(coin);
        _world.CreatePlayerCorpse(runa, Room);

        await Type(typed, "You get a coin from the corpse of Runa.");

        Assert.Equal([coin], Thor.Inventory);
        string[] expected = logged ? ["[LOOT] Thor looting the corpse of Runa."] : [];
        Assert.Equal(
            expected,
            _game.Log.GetSnapshot().Select(record => record.Message).Where(message => message.StartsWith("[LOOT]")));
    }

    // ===== 8 and 9. Wearing, wielding and holding =====

    [Fact]
    public async Task WearAllRing_WearsTwo_AndLeavesTheThird()
    {
        await Type("wear all.ring", "You don't have that.");
        await Type("wear ring", "You don't have that.");

        var helmet = Carry(Item("helmet", "a helmet", "Head"));
        var rings = Enumerable.Range(0, 3).Select(_ => Carry(Item("ring", "a ring", "Finger"))).ToList();

        await Type("wear all.ring");

        Assert.Equal([rings[2], rings[1]], Thor.Equipment.Values);
        Assert.Equal([rings[0], helmet], Thor.Inventory);

        await Type("wear all.ring", "You can't wear any ring.");
    }

    [Fact]
    public async Task SeveralAtOnce_CantBeWieldedHeldOrOpened()
    {
        Carry(Item("sword", "a sword", "Wield"));
        Carry(Item("torch", "a torch", "Hold"));
        var bag = Carry(Bag("a bag"));
        bag.IsClosed = true;

        await Type("wield all.sword", "You don't have that.");
        await Type("hold all.torch", "You don't have that.");
        await Type("open all.bag", "I see no all.bag here.");

        Assert.Empty(Thor.Equipment);
        Assert.True(bag.IsClosed);
    }

    // ===== 10 and 11. Words that mean something, and that don't =====

    [Fact]
    public async Task Get_TakesAWholeKeyword_InAnyCase()
    {
        OnFloor(Item("sword long", "a long sword"));
        OnFloor(Item("scroll", "a scroll of invisibility"));

        await Type("get swo", "You don't see a swo here.");
        await Type("get invisibility", "You don't see an invisibility here.");
        await Type("get SWORD", "You get a long sword.");
        await Type("drop long", "You drop a long sword.");
    }

    [Theory]
    [InlineData("x.sword")]
    [InlineData("0.sword")]
    [InlineData(".sword")]
    [InlineData("all.")]
    [InlineData("99999999999.sword")]
    public async Task WhatMeansNothing_MovesNothing(string word)
    {
        var carried = Carry(Item("sword", "a sword", "Head", "Wield", "Hold"));
        var bag = Carry(Bag("a bag"));
        var inside = Item("sword", "a sword");
        bag.AddItem(inside);
        var worn = Item("sword", "a sword", "Feet");
        Thor.Equip(worn, EquipmentSlot.Feet);
        var floor = OnFloor(Item("sword", "a sword"));

        foreach (var typed in new[]
                 {
                     $"get {word}", $"get {word} bag", $"get {word} all.bag", $"get sword {word}", $"drop {word}",
                     $"put {word} bag", $"put sword {word}", $"remove {word}", $"wear {word}", $"wield {word}", $"hold {word}"
                 })
        {
            await _game.Type(_thor, typed);

            Assert.Single(_thor.Lines());
            Assert.Equal([bag, carried], Thor.Inventory);
            Assert.Equal([inside], bag.Contents);
            Assert.Equal([worn], Thor.Equipment.Values);
            Assert.Equal([floor], OnTheFloor);
        }
    }

    [Fact]
    public async Task Look_FindsWhatIsCarriedFirst()
    {
        Carry(Sword("Yours."));
        OnFloor(Sword("Rusty."));
        OnFloor(Sword("Shiny."));

        await Type("look sword", "Yours.");
        await Type("examine 2.sword", "Shiny.");
        await Type("look 3.sword", "You don't see that here.");
    }

    /// <summary>He types it, and reads these lines; without any, whatever he reads is thrown away.</summary>
    private async Task Type(string typed, params string[] read)
    {
        await _game.Type(_thor, typed);

        var lines = _thor.Lines();
        if (read.Length > 0)
        {
            Assert.Equal(read, lines);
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

    private ObjectInstance Item(string keywords, string shortDescription, params string[] wearSlots) =>
        Make(_ids + 1, keywords, shortDescription, "Desc", wearSlots);

    private ObjectInstance Key() => Make(KeyId, "key", "a key", "Desc");

    private ObjectInstance Sword(string description) => Make(_ids + 1, "sword", "a sword", description);

    private ObjectInstance Make(
        int definitionId, string keywords, string shortDescription, string description, params string[] wearSlots) =>
        new(++_ids, new ObjectDefinition(
            definitionId, keywords, shortDescription, "Something lies here.", description, "Other",
            [.. wearSlots, "Take"], [], null, [], 1, 10, []));

    /// <summary>Open, and Thor's key fits it.</summary>
    private ObjectInstance Bag(string shortDescription, string keywords = "bag") => new(++_ids, new ObjectDefinition(
        _ids, keywords, shortDescription, "A bag lies here.", "Desc", "container", ["Take"], [],
        new ObjectDetails { Container = new ObjectContainer(100, new List<string> { "Closeable" }, KeyId, 0, 0, 0) },
        [], 1, 10, []));
}

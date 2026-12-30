using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Commands;

/// <summary>
/// What Thor and those in the room read of things, whose names bring their own "a" or "the"
/// (docs/intents/73-things-keep-their-own-article.md).
/// </summary>
public sealed class ThingSentenceTests : IDisposable
{
    private const int Room = 1;
    private const int Arena = 2;
    private const int Den = 3;
    private const int KeyId = 500;
    private const int NoKeyhole = -1;

    private readonly List<ObjectInstance> _floor = [];
    private readonly WorldState _world;
    private readonly TestGame _game;
    private readonly TestConnection _thor;
    private readonly TestConnection _runa;
    private int _ids;

    public ThingSentenceTests()
    {
        _world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition>
            {
                [Room] = new(Room, "Room", "Desc", new List<ExitDefinition>()),
                [Arena] = new(Arena, "Arena", "Desc", new List<ExitDefinition>()),
                [Den] = new(Den, "Den", "Desc", new List<ExitDefinition>(), RoomFlags.Private)
            }),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            new Dictionary<int, List<MobInstance>> { [Room] = new() },
            new Dictionary<int, List<ObjectInstance>> { [Room] = _floor },
            new List<ZoneDefinition>());
        _game = new TestGame(_world);
        _thor = _game.Connect(new PlayerState(1, "Thor", Room, level: 10, "warrior", "human", sex: Sex.Male));
        _runa = _game.Connect(new PlayerState(2, "Runa", Room, level: 10, "warrior", "human", sex: Sex.Female));
    }

    private PlayerState Thor => _thor.Context.Player;

    public void Dispose()
    {
        _runa.Dispose();
        _thor.Dispose();
        _game.Dispose();
    }

    // ===== get and put =====

    [Fact]
    public async Task WhatIsPutAndTaken_IsReadByThorAndByTheRoom()
    {
        Carry(Bag());
        Carry(Item("sword", "a sword"));

        await Type("put sword bag", "You put a sword in a bag.");
        Assert.Equal(["Thor puts a sword in a bag."], _runa.Lines());

        await Type("get sword bag", "You get a sword from a bag.");
        Assert.Equal(["Thor gets a sword from a bag."], _runa.Lines());
    }

    [Fact]
    public async Task WhatIsPutAndTaken_IsOnlySeen()
    {
        Carry(Bag());
        Carry(Item("sword", "a sword"));
        BlindRuna();

        await Type("put sword bag", "You put a sword in a bag.");
        await Type("get sword bag", "You get a sword from a bag.");

        Assert.Empty(_runa.Lines());
    }

    [Theory]
    [InlineData("get coin stone", "A stone is not a container.")]
    [InlineData("get all bag", "A bag doesn't contain anything you can get.")]
    [InlineData("get sword bag", "There doesn't seem to be a sword in a bag.")]
    [InlineData("get 2.sword bag", "There doesn't seem to be a 2.sword in a bag.")]
    [InlineData("get axe bag", "There doesn't seem to be an axe in a bag.")]
    [InlineData("get all.sword bag", "You can't find any swords in a bag.")]
    [InlineData("get all.sword", "You don't see any swords here.")]
    [InlineData("put anvil stone", "A stone is not a container.")]
    [InlineData("put anvil bag", "An anvil won't fit in a bag.")]
    [InlineData("put bag bag", "You attempt to fold it into itself, but fail.")]
    [InlineData("put sword bag", "You aren't carrying a sword.")]
    [InlineData("put 2.anvil bag", "You aren't carrying a 2.anvil.")]
    [InlineData("put all.sword bag", "You don't seem to have any swords.")]
    [InlineData("put all.bag bag", "You don't seem to have any bags.")]
    [InlineData("get $n", "You don't see a $n here.")]
    [InlineData("get {a^b}", "You don't see a {a^b} here.")]
    [InlineData("get sword $p", "You don't have a $p.")]
    [InlineData("get $p bag", "There doesn't seem to be a $p in a bag.")]
    [InlineData("get all.$P bag", "You can't find any $Ps in a bag.")]
    [InlineData("get x.$n bag", "Invalid target: x.$n")]
    [InlineData("get coin all.$n", "You can't seem to find any $ns here.")]
    [InlineData("put $p bag", "You aren't carrying a $p.")]
    [InlineData("put stone $n", "You don't see a $n here.")]
    [InlineData("look in $n", "You don't see a $n here.")]
    [InlineData("enter $n", "There is no $n here that you can enter.")]
    [InlineData("activate $n", "There is no $n here.")]
    [InlineData("activate mirror", "You can't seem to activate the mirror...")]
    public async Task WhatIsRefused_MovesNothing_AndOnlyThorReadsIt(string typed, string read)
    {
        var stone = Carry(Item("stone", "a stone"));
        var bag = Carry(Bag());
        var anvil = Carry(Item("anvil", "an anvil", weight: 1000));
        var mirror = OnFloor(Item("mirror", "a mirror"));

        await Type(typed, read);

        Assert.Empty(_runa.Lines());
        Assert.Equal([anvil, bag, stone], Thor.Inventory);
        Assert.Empty(bag.Contents);
        Assert.Equal([mirror], _world.GetObjectsInRoom(Room));
    }

    [Theory]
    [InlineData("get sword bag", "A bag is closed.")]
    [InlineData("get all bag", "A bag is closed.")]
    [InlineData("put stone bag", "You'd better open it first!")]
    [InlineData("put all bag", "You'd better open it first!")]
    [InlineData("look in bag", "It is closed.")]
    [InlineData("look bag", "Desc")]
    [InlineData("examine bag", "Desc", "When you look inside, you see:", "It is closed.")]
    public async Task AClosedBag_GivesAndTakesNothing_AndDoesntShowWhatIsInIt(string typed, params string[] read)
    {
        var bag = Carry(Bag());
        var sword = Item("sword", "a sword");
        bag.AddItem(sword);
        bag.IsClosed = true;
        Carry(Item("stone", "a stone"));

        await Type(typed, read);

        Assert.Equal([sword], bag.Contents);
        Assert.Equal(2, Thor.Inventory.Count);
        Assert.Empty(_runa.Lines());
    }

    [Fact]
    public async Task GetAllPotionAllBag_AnswersBagByBag_CarriedFirst()
    {
        var empty = OnFloor(Bag("a green bag"));
        var open = Carry(Bag("a red bag"));
        var potion = Item("potion", "a potion");
        var coin = Item("coin", "a coin");
        open.AddItem(coin);
        open.AddItem(potion);
        var closed = Carry(Bag("a blue bag"));
        closed.AddItem(Item("potion", "a potion"));
        closed.IsClosed = true;

        await Type(
            "get all.potion all.bag",
            "A blue bag is closed.", "You get a potion from a red bag.", "You can't find any potions in a green bag.");

        Assert.Equal([potion, closed, open], Thor.Inventory);
        Assert.Equal([coin], open.Contents);
        Assert.Single(closed.Contents);
        Assert.Empty(empty.Contents);
        Assert.Equal(["Thor gets a potion from a red bag."], _runa.Lines());
    }

    [Fact]
    public async Task PutAll_SaysWhatDoesntFit_AndGoesOn()
    {
        var bag = Carry(Bag());
        await Type("put all bag", "You don't seem to have anything to put in it.");

        var stone = Carry(Item("stone", "a stone"));
        var anvil = Carry(Item("anvil", "an anvil", weight: 1000));
        var coin = Carry(Item("coin", "a coin"));

        await Type(
            "put all bag",
            "You put a coin in a bag.", "An anvil won't fit in a bag.", "You put a stone in a bag.");

        Assert.Equal([stone, coin], bag.Contents);
        Assert.Equal([anvil, bag], Thor.Inventory);
        Assert.Equal(["Thor puts a coin in a bag.", "Thor puts a stone in a bag."], _runa.Lines());
    }

    // ===== open, close, lock and unlock =====

    [Theory]
    [InlineData(false, "Thor", "a bag")]
    [InlineData(true, "Someone", "something")]
    public async Task WhatIsDoneToTheLid_IsToldToTheRoom(bool blind, string who, string what)
    {
        Carry(Bag());
        Carry(Item("key", "a key", id: KeyId));
        if (blind)
        {
            BlindRuna();
        }

        await Type("close bag", "Ok.");
        await Type("lock bag", "*Cluck*");
        await Type("unlock bag", "*Click*");
        await Type("open bag", "Ok.");

        Assert.Equal(
            [
                $"{who} closes {what}.", $"{who} locks {what} - 'cluck', it says.", $"{who} unlocks {what}.",
                $"{who} opens {what}."
            ],
            _runa.Lines());
    }

    /// <summary>Several are true of most of these, and the first that legacy asks is the one that is read.</summary>
    [Theory]
    [InlineData("open bag", false, false, false, KeyId, "But it's already open!")]
    [InlineData("open bag", true, false, false, KeyId, "But it's already open!")]
    [InlineData("open bag", false, true, true, KeyId, "You can't do that.")]
    [InlineData("open bag", true, true, true, KeyId, "It seems to be locked.")]
    [InlineData("close bag", false, true, false, KeyId, "But it's already closed!")]
    [InlineData("close bag", true, true, false, KeyId, "But it's already closed!")]
    [InlineData("close bag", false, false, false, KeyId, "That's impossible.")]
    [InlineData("lock bag", true, false, false, NoKeyhole, "Maybe you should close it first...")]
    [InlineData("lock bag", true, true, false, NoKeyhole, "That thing can't be locked.")]
    [InlineData("lock bag", true, true, true, KeyId + 1, "You don't seem to have the proper key.")]
    [InlineData("lock bag", true, true, true, KeyId, "It is locked already.")]
    [InlineData("unlock bag", true, false, true, NoKeyhole, "Silly - it ain't even closed!")]
    [InlineData("unlock bag", true, true, false, NoKeyhole, "Odd - you can't seem to find a keyhole.")]
    [InlineData("unlock bag", true, true, false, KeyId + 1, "You don't seem to have the proper key.")]
    [InlineData("unlock bag", true, true, false, KeyId, "Oh.. it wasn't locked, after all.")]
    public async Task TheLid_IsRefusedInLegacysOrder(
        string typed, bool hasLid, bool closed, bool locked, int keyId, string read)
    {
        var bag = Carry(Bag(hasLid: hasLid, keyId: keyId));
        (bag.IsClosed, bag.IsLocked) = (closed, locked);
        Carry(Item("key", "a key", id: KeyId));

        await Type(typed, read);

        Assert.Equal((closed, locked), (bag.IsClosed, bag.IsLocked));
        Assert.Empty(_runa.Lines());
    }

    // ===== look, and what is worn =====

    [Fact]
    public async Task Examine_IsLookAt_AndThenLookIn()
    {
        var bag = Carry(Bag());
        await Type("look bag", "Desc");
        await Type("look in bag", "bag (carried) :", "      Nothing.");
        await Type("examine bag", "Desc", "When you look inside, you see:", "bag (carried) :", "      Nothing.");

        var sword = Item("sword", "a sword");
        bag.AddItem(sword);
        bag.AddItem(new ObjectInstance(++_ids, sword.Definition));
        bag.AddItem(Item("potion", "a potion"));
        await Type("look in bag", "bag (carried) :", "     a potion", "( 2) a sword");
        await Type(
            "examine bag", "Desc", "When you look inside, you see:", "bag (carried) :", "     a potion", "( 2) a sword");

        Carry(Item("stone", "a stone"));
        await Type("examine stone", "Desc");
    }

    /// <summary>A player's name is enough by its beginning, and goes before a thing.</summary>
    [Fact]
    public async Task ExaminingAPlayer_DoesntLookInsideAThingWithThatKeyword()
    {
        Carry(new ObjectInstance(++_ids, Bag().Definition with { Name = "run" })).AddItem(Item("sword", "a sword"));

        await _game.Type(_thor, "look run");
        var looked = _thor.Lines();
        await _game.Type(_thor, "examine run");

        Assert.NotEqual(["Desc"], looked);
        Assert.Equal(looked, _thor.Lines());
    }

    [Fact]
    public async Task Examine_ShowsWhatIsInACorpse()
    {
        const string Lies = "The corpse of Freya is lying here.";
        _world.CreatePlayerCorpse(new PlayerState(3, "Freya", Room), Room);
        await Type("examine corpse", Lies, "When you look inside, you see:", "corpse (here) :", "      Nothing.");

        _world.GetObjectsInRoom(Room)[0].AddItem(Item("helmet", "a bronze helmet"));
        await Type("look corpse", Lies);
        await Type("examine corpse", Lies, "When you look inside, you see:", "corpse (here) :", "     a bronze helmet");
    }

    [Fact]
    public async Task WhatCantBeHeldOrWielded_IsNamed()
    {
        Carry(Item("club", "a club", wearSlots: ["WieldTwoHanded"]));
        Carry(Item("sword", "a sword", wearSlots: ["Wield"]));
        Carry(Item("dagger", "a dagger", wearSlots: ["Wield"]));

        await Type("hold club", "You can't hold a club, wield it instead.");
        await Type("wield sword", "You wield a sword.");
        await Type("wield dagger", "You're already wielding a sword.");
        await Type("hold dagger", "You grab a dagger.");
        await Type("remove sword", "You stop using a sword.");
        await Type("hold sword", "You're already holding a dagger.");
    }

    // ===== Portals =====

    [Theory]
    [InlineData(PortalState.ClosedFlag, Arena, -1, -1, "The arena entrance appears to be closed.")]
    [InlineData(PortalState.LockedFlag, Arena, -1, -1, "The arena entrance appears to be locked.")]
    [InlineData(0, Arena, 50, -1, "You are too weak to enter the arena entrance.")]
    [InlineData(0, Arena, -1, 5, "You are too powerful to enter the arena entrance.")]
    [InlineData(0, Den, -1, -1, "The arena entrance repels your entry.")]
    [InlineData(0, 99, -1, -1, "It appears to be broken...")]
    public async Task APortalThatRefuses_IsNamed(int flags, int destination, int minLevel, int maxLevel, string read)
    {
        OnFloor(Portal(destination, flags, minLevel, maxLevel));

        await Type("enter entrance", read);

        Assert.Equal(Room, Thor.RoomId);
        Assert.Empty(_runa.Lines());
    }

    [Fact]
    public async Task APortal_IsActivatedAndEntered()
    {
        OnFloor(Portal(Arena, PortalState.ClosedFlag));
        Carry(Item("ticket", "a ticket", id: KeyId));

        await Type("activate entrance", "You activate the arena entrance.");
        await _game.Type(_thor, "enter entrance");

        Assert.Equal("You disappear into the arena entrance.", _thor.Lines()[0]);
        Assert.Equal(
            ["Thor activates the arena entrance.", "Thor disappears into the arena entrance."], _runa.Lines());
    }

    /// <summary>Nobody did it, so whoever is blind reads it too.</summary>
    [Fact]
    public void APortalThatCloses_IsToldToEveryoneInItsRoom()
    {
        using var freya = _game.Connect(new PlayerState(3, "Freya", Arena, level: 10, "warrior", "human", sex: Sex.Female));
        BlindRuna();
        var portal = OnFloor(Portal(Arena, flags: 0, hours: 1));

        _game.PassPortalHour();

        Assert.True(portal.Portal!.IsClosed);
        Assert.Equal(["The arena entrance closes mysteriously."], _thor.Lines());
        Assert.Equal(["Something closes mysteriously."], _runa.Lines());
        Assert.Empty(freya.Lines());
    }

    // ===== Helpers =====

    private async Task Type(string typed, params string[] read)
    {
        await _game.Type(_thor, typed);
        Assert.Equal(read, _thor.Lines());
    }

    private void BlindRuna() => _runa.Context.Player.AddAffect(new Affect
    {
        Source = AffectSource.File(1), Name = "Blindness", DurationHours = 5, InvocationLevel = 10, Flag = Blindness.Flag
    });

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

    private ObjectInstance Item(
        string keywords, string shortDescription, int weight = 1, int? id = null, params string[] wearSlots) =>
        new(++_ids, new ObjectDefinition(
            id ?? _ids, keywords, shortDescription, "Something lies here.", "Desc", "Other", [.. wearSlots, "Take"], [],
            null, [], weight, 10, []));

    /// <summary>Open.</summary>
    private ObjectInstance Bag(string shortDescription = "a bag", bool hasLid = true, int keyId = KeyId) =>
        new(++_ids, new ObjectDefinition(
            _ids, "bag", shortDescription, "A bag lies here.", "Desc", "container", ["Take"], [],
            new ObjectDetails
            {
                Container = new ObjectContainer(
                    100, hasLid ? new List<string> { "Closeable" } : new List<string>(), keyId, 0, 0, 0)
            },
            [], 1, 10, []));

    private ObjectInstance Portal(int destination, int flags, int minLevel = -1, int maxLevel = -1, int hours = -1) =>
        new(++_ids, new ObjectDefinition(
            _ids, "entrance arena", "the arena entrance", "An entrance is here.", "Desc", "Portal", [], [], null,
            [destination, flags, KeyId, minLevel, maxLevel, hours], 0, 0, []));
}

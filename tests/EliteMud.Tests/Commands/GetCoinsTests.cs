using EliteMud.Application.Characters;
using EliteMud.Application.Combat;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Commands;

/// <summary>
/// Coins that are taken become gold, wherever they were (docs/intents/74-mobs-carry-gold.md). The mobs and the treasure are
/// the real ones.
/// </summary>
public sealed class GetCoinsTests : IDisposable
{
    private const int Room = 1;
    private const int Halfling = 544;
    private const int Janitor = 3061;
    private const int HugeTreasure = 7210;

    private readonly List<ObjectInstance> _floor = [];
    private readonly WorldState _world;
    private readonly TestGame _game;
    private readonly TestConnection _thor;
    private readonly TestConnection _runa;
    private int _ids = 1000; // away from the world's own, which begin at 0

    public GetCoinsTests()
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
        _runa = _game.Connect(new PlayerState(2, "Runa", Room, level: 10, "warrior", "human", sex: Sex.Female));
    }

    private PlayerState Thor => _thor.Context.Player;

    public void Dispose()
    {
        _runa.Dispose();
        _thor.Dispose();
        _game.Dispose();
    }

    // ===== What a mob leaves =====

    [Fact]
    public async Task KillingTheHalfling_LeavesItsGold_WhichThorGets()
    {
        var helmet = Item("helmet", "a bronze helmet");
        var halfling = Mob(Halfling);
        halfling.Equip(helmet, EquipmentSlot.Head);
        _world.Population.Enter(halfling, Room);
        Kill(halfling);

        await Type("look in corpse", "corpse (here) :", "     a bronze helmet", "     a small pile of gold coins");
        await Type(
            "get all corpse",
            "You get a bronze helmet from the corpse of the halfling.",
            "You get 55 gold coins from the corpse of the halfling.");

        Assert.Equal(
            [
                "Thor gets a bronze helmet from the corpse of the halfling.",
                "Thor gets 55 gold coins from the corpse of the halfling."
            ],
            _runa.Lines());
        Assert.Equal(55, Thor.Purse.Coins);
        Assert.Equal([helmet], Thor.Inventory);
        Assert.Empty(Assert.Single(_floor).Contents);

        await _game.Type(_thor, "score");
        Assert.Contains(_thor.Lines(), line => line.EndsWith("and have 55 gold coins."));
    }

    [Theory]
    [InlineData("get coins corpse")]
    [InlineData("get gold corpse")]
    public async Task NamingTheCoins_TakesOnlyThem(string typed)
    {
        var helmet = Item("helmet", "a bronze helmet");
        var halfling = Mob(Halfling);
        halfling.Equip(helmet, EquipmentSlot.Head);
        var corpse = _world.CreateMobCorpse(halfling, Room);

        await Type(typed, "You get 55 gold coins from the corpse of the halfling.");

        Assert.Equal([helmet], corpse.Contents);
        Assert.Equal(55, Thor.Purse.Coins);
        Assert.Empty(Thor.Inventory);
    }

    [Fact]
    public async Task AllCoinsFromAllCorpses_IsALineForEach()
    {
        _world.CreateMobCorpse(Mob(Halfling), Room);
        _world.CreateMobCorpse(Mob(Halfling), Room);

        await Type(
            "get all.coins all.corpse",
            "You get 55 gold coins from the corpse of the halfling.",
            "You get 55 gold coins from the corpse of the halfling.");

        Assert.Equal(110, Thor.Purse.Coins);
    }

    /// <summary>Its file says nothing of gold, and it is level 1.</summary>
    [Fact]
    public async Task TheJanitor_HasOneCoin()
    {
        _world.CreateMobCorpse(Mob(Janitor), Room);

        await Type("look in corpse", "corpse (here) :", "     a gold coin");
        await Type("get coin corpse", "You get 1 gold coin from the corpse of the Janitor.");

        Assert.Equal(1, Thor.Purse.Coins);
    }

    [Fact]
    public void AMobWithoutGold_LeavesNoCoins()
    {
        var poor = new MobInstance(++_ids, RealWorld.State.MobDefinitions[Halfling] with { Gold = 0 });

        Assert.Empty(_world.CreateMobCorpse(poor, Room).Contents);
    }

    [Fact]
    public async Task CoinsAMobPickedUp_AreInItsCorpseWithItsOwn()
    {
        var found = OnFloor(Pile(500));
        var halfling = Mob(Halfling);
        Assert.True(_world.TakeObjectForMob(halfling, found.InstanceId, Room));
        Assert.Equal((55, found), (halfling.Purse.Coins, Assert.Single(halfling.Inventory)));

        _world.CreateMobCorpse(halfling, Room);
        await Type(
            "get all corpse",
            "You get 55 gold coins from the corpse of the halfling.",
            "You get 500 gold coins from the corpse of the halfling.");

        Assert.Equal(555, Thor.Purse.Coins);
    }

    [Fact]
    public async Task ThorGetsHisOwnGoldBack()
    {
        Thor.Purse.Hold(500);
        _world.CreatePlayerCorpse(Thor, Room);
        Assert.Equal(0, Thor.Purse.Coins);

        await Type("look in corpse", "corpse (here) :", "     a pile of gold coins");
        await Type("get coins corpse", "You get 500 gold coins from the corpse of Thor.");

        Assert.Equal(500, Thor.Purse.Coins);
        Assert.Empty(Thor.Inventory);
    }

    // ===== On the floor, and from the zone files =====

    [Fact]
    public async Task CoinsOnTheFloor_AreAPileUntilTheyAreTaken()
    {
        OnFloor(Pile(55));

        await _game.Type(_thor, "look");
        Assert.Contains("A small pile of gold coins is lying here.", _thor.Lines());
        await Type("look coins", "There are about 50 coins.");
        await Type("get coins", "You get 55 gold coins.");

        Assert.Equal(["Thor gets 55 gold coins."], _runa.Lines());
        Assert.Equal(55, Thor.Purse.Coins);
        Assert.Empty(Thor.Inventory);
        Assert.Empty(_floor);
        await Type("get coins", "You don't see a coins here.");
    }

    [Theory]
    [InlineData(false, "get treasure", "You get 14503 gold coins.")]
    [InlineData(true, "get treasure chest", "You get 14503 gold coins from a chest.")]
    public async Task ATreasureFromAZoneFile_IsWhatItsFileSays(bool inAChest, string typed, string read)
    {
        var treasure = new ObjectInstance(++_ids, RealWorld.State.ObjectDefinitions[HugeTreasure]);
        if (inAChest)
        {
            OnFloor(Chest()).AddItem(treasure);
        }
        else
        {
            OnFloor(treasure);
        }

        await Type(typed, read);

        Assert.Equal(14_503, Thor.Purse.Coins);
        Assert.Empty(Thor.Inventory);
        Assert.DoesNotContain(treasure, _floor.SelectMany(thing => thing.Contents).Concat(_floor));
    }

    [Fact]
    public async Task MoneyWithoutAnAmount_StaysAThing()
    {
        var empty = OnFloor(new ObjectInstance(
            ++_ids, RealWorld.State.ObjectDefinitions[HugeTreasure] with { Details = null, Values = [0] }));

        await Type("get treasure", "You get a huge treasure.");

        Assert.Equal([empty], Thor.Inventory);
        Assert.Equal(0, Thor.Purse.Coins);
    }

    // ===== Who reads it, and how much there is room for =====

    [Fact]
    public async Task BlindRuna_ReadsNothing()
    {
        _runa.Context.Player.AddAffect(new Affect
        {
            Source = AffectSource.File(1), Name = "Blindness", DurationHours = 5, InvocationLevel = 10,
            Flag = Blindness.Flag
        });
        OnFloor(Pile(55));
        _world.CreateMobCorpse(Mob(Halfling), Room);

        await Type("get coins", "You get 55 gold coins.");
        await Type("get coins corpse", "You get 55 gold coins from the corpse of the halfling.");

        Assert.Empty(_runa.Lines());
    }

    /// <summary>On the floor and in a chest, with room for 10 of the 55.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CoinsThatDontFit_AreLeftAsASmallerPile(bool inChest)
    {
        Thor.Purse.Hold(int.MaxValue - 10);
        var chest = OnFloor(Chest());
        if (inChest)
        {
            chest.AddItem(Item("ring", "a ring"));
            chest.AddItem(Pile(55));
        }
        else
        {
            OnFloor(Pile(55));
            OnFloor(Item("ring", "a ring"));
        }

        var (what, from) = inChest ? ("all chest", " from a chest") : ("all.coins", "");
        string[] ring = inChest ? ["You get a ring from a chest."] : [];
        await Type($"get {what}", [$"You get 10 gold coins{from}.", "You can't carry any more gold.", .. ring]);
        Assert.Equal(int.MaxValue, Thor.Purse.Coins);
        Assert.DoesNotContain(Thor.Inventory, thing => Coins.In(thing) is not null);
        Assert.Contains($"Thor gets 10 gold coins{from}.", _runa.Lines());

        var left = Assert.Single(inChest ? chest.Contents : _floor, thing => Coins.In(thing) is not null);
        Assert.Equal(45, Coins.In(left));

        // Without any room the pile isn't touched
        await Type(inChest ? "get coins chest" : "get coins", "You can't carry any more gold.");
        Assert.Same(left, Assert.Single(inChest ? chest.Contents : _floor, thing => Coins.In(thing) is not null));
        Assert.Empty(_runa.Lines());

        Thor.Purse.Hold(0);
        await Type(inChest ? "get coins chest" : "get coins", $"You get 45 gold coins{from}.");
        Assert.Equal(45, Thor.Purse.Coins);
    }

    [Fact]
    public async Task APileThatJustFits_IsTakenWhole()
    {
        Thor.Purse.Hold(int.MaxValue - 55);
        OnFloor(Pile(55));

        await Type("get coins", "You get 55 gold coins.");

        Assert.Equal(int.MaxValue, Thor.Purse.Coins);
        Assert.Empty(_floor);
    }

    // ===== Helpers =====

    private async Task Type(string typed, params string[] read)
    {
        await _game.Type(_thor, typed);
        Assert.Equal(read, _thor.Lines());
    }

    private void Kill(MobInstance mob)
    {
        var attempt = Attack.Start(Thor, mob, AttackRules.Standard(_world), Sight.Standard);
        _game.Service<CombatDamage>().Apply(Assert.IsType<AttackAttempt.Allowed>(attempt).Attack, 500);
        Assert.False(_world.Population.IsInWorld(mob));
        _thor.Lines(); // what is read of the fight is for other tests
        _runa.Lines();
    }

    private MobInstance Mob(int id) => new(++_ids, RealWorld.State.MobDefinitions[id]);

    private ObjectInstance OnFloor(ObjectInstance thing)
    {
        _floor.Add(thing);
        return thing;
    }

    private ObjectInstance Pile(int amount) => new(++_ids, Coins.Pile(amount, Random.Shared));

    private ObjectInstance Item(string keywords, string shortDescription) => new(++_ids, new ObjectDefinition(
        _ids, keywords, shortDescription, "Something lies here.", "Desc", "Other", ["Take"], [], null, [], 1, 10, []));

    private ObjectInstance Chest() => new(++_ids, new ObjectDefinition(
        _ids, "chest", "a chest", "A chest stands here.", "Desc", "container", [], [],
        new ObjectDetails { Container = new ObjectContainer(100, new List<string>(), 0, 0, 0, 0) }, [], 1, 10, []));
}

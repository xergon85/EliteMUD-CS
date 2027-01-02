using EliteMud.Application.Characters;
using EliteMud.Application.Combat;
using EliteMud.Application.Commands;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Commands;

/// <summary>
/// Coins that leave a purse, for the floor or for someone else's (docs/intents/76-everyone-has-a-purse.md). Thor carries a
/// sword and has 155 coins. Runa, Freya and an orc with 7 coins are beside him.
/// </summary>
public sealed class DropAndGiveCoinsTests : IDisposable
{
    private const int Room = 1;
    private const int OrcsOwn = 7;

    private static readonly MobDefinition OrcDefinition = Definition("orc", "the orc", OrcsOwn);

    private readonly List<ObjectInstance> _floor = [];
    private readonly WorldState _world;
    private readonly TestGame _game;
    private readonly TestConnection _thor;
    private readonly TestConnection _runa;
    private readonly TestConnection _freya;
    private readonly MobInstance _orc = new(1, OrcDefinition);
    private readonly ObjectInstance _sword = new(1000, new ObjectDefinition(
        1000, "sword", "a sword", "A sword lies here.", "Desc", "Other", ["Take"], [], null, [], 1, 10, []));

    public DropAndGiveCoinsTests()
    {
        _world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition>
            {
                [Room] = new(Room, "Room", "Desc", new List<ExitDefinition>())
            }),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            new Dictionary<int, List<MobInstance>> { [Room] = [_orc] },
            new Dictionary<int, List<ObjectInstance>> { [Room] = _floor },
            new List<ZoneDefinition>());
        _game = new TestGame(_world);
        _thor = _game.Connect(new PlayerState(1, "Thor", Room, level: 10, "warrior", "human", sex: Sex.Male)
        {
            Purse = new Purse(155)
        });
        _runa = _game.Connect(new PlayerState(2, "Runa", Room, level: 10, "warrior", "human", sex: Sex.Female));
        _freya = _game.Connect(new PlayerState(3, "Freya", Room, level: 10, "warrior", "human", sex: Sex.Female));
        Thor.AddToInventory(_sword);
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

    // ===== Dropping =====

    [Theory]
    [InlineData("drop 100 coins")]
    [InlineData("drop 100 coin")]
    [InlineData("drop 100 gold")]
    [InlineData("drop 100 COINS")]
    public async Task DroppedCoins_AreAPile_WhichRunaTakes(string typed)
    {
        await Type(typed, "You drop some gold.");

        Assert.Equal(["Thor drops some gold."], _runa.Lines());
        Assert.Equal(["Thor drops some gold."], _freya.Lines());
        Assert.Equal(55, Thor.Purse.Coins);
        Assert.Equal(100, Coins.In(Assert.Single(_floor)));

        await _game.Type(_runa, "get coins");
        Assert.Equal(["You get 100 gold coins."], _runa.Lines());
        Assert.Equal(100, Runa.Purse.Coins);
        Assert.Empty(_floor);
    }

    [Fact]
    public async Task AfterDroppingCoins_TheNextLineWaitsARound()
    {
        await Type("drop 100 coins", "You drop some gold.");

        await Type("get coins");
        Assert.Equal(55, Thor.Purse.Coins);

        await _game.Tick();
        await _game.Pulse();
        Assert.Equal(["You get 100 gold coins."], _thor.Lines());
        Assert.Equal(155, Thor.Purse.Coins);
    }

    [Fact]
    public async Task DropAll_DropsNoGold()
    {
        await Type("drop all", "You drop a sword.");

        Assert.Equal([_sword], _floor);
        Assert.Equal((155, 0), (Thor.Purse.Coins, Thor.WaitState));
    }

    // ===== Giving =====

    [Theory]
    [InlineData("give 100 coins runa")]
    [InlineData("give 100 coin runa")]
    [InlineData("give 100 gold runa")]
    [InlineData("give 100 coins to runa")]
    public async Task GivenCoins_AreInRunasPurse(string typed)
    {
        await Type(typed, "Ok.");

        Assert.Equal(["Thor gives you 100 gold coins."], _runa.Lines());
        Assert.Equal(["Thor gives some gold to Runa."], _freya.Lines());
        Assert.Equal((55, 100), (Thor.Purse.Coins, Runa.Purse.Coins));
        Assert.Empty(_floor);

        // It costs no waiting
        await Type("drop sword", "You drop a sword.");
    }

    [Fact]
    public async Task OneCoin_IsOneCoin()
    {
        await Type("give 1 coin runa", "Ok.");

        Assert.Equal(["Thor gives you 1 gold coin."], _runa.Lines());
    }

    [Fact]
    public async Task WhatTheOrcIsGiven_IsInItsCorpse_AndNotInTheNextOrc()
    {
        await Type("give 100 coins orc", "Ok.");
        Assert.Equal(["Thor gives some gold to the orc."], _runa.Lines());
        Assert.Equal(["Thor gives some gold to the orc."], _freya.Lines());
        Assert.Equal(OrcsOwn + 100, _orc.Purse.Coins);

        var attempt = Attack.Start(Thor, _orc, AttackRules.Standard(_world), Sight.Standard);
        _game.Service<CombatDamage>().Apply(Assert.IsType<AttackAttempt.Allowed>(attempt).Attack, 500);

        var corpse = Assert.Single(_floor);
        Assert.Equal(OrcsOwn + 100, Coins.In(Assert.Single(corpse.Contents)));
        Assert.Equal(0, _orc.Purse.Coins);
        Assert.Equal(OrcsOwn, new MobInstance(2, OrcDefinition).Purse.Coins);
    }

    [Fact]
    public async Task OfTwoGuards_TheNumberSaysWhich()
    {
        MobInstance[] guards = [new(10, Definition("guard", "a guard", 0)), new(11, Definition("guard", "a guard", 0))];
        foreach (var guard in guards)
        {
            _world.Population.Enter(guard, Room);
        }

        await Type("give 5 gold 2.guard", "Ok.");
        var second = Assert.Single(guards, guard => guard.Purse.Coins == 5);
        await Type("give 6 gold guard", "Ok.");

        Assert.Equal(5, second.Purse.Coins);
        Assert.Equal(6, guards.Single(guard => guard != second).Purse.Coins);
    }

    [Fact]
    public void AMob_GivesFromItsOwnPurse()
    {
        _game.Run<GiveCommand>(_orc, "5 gold runa");

        Assert.Equal(["The orc gives you 5 gold coins."], _runa.Lines());
        Assert.Equal((OrcsOwn - 5, 5), (_orc.Purse.Coins, Runa.Purse.Coins));
    }

    // ===== Room in the purse =====

    [Fact]
    public async Task WhatRunaHasNoRoomFor_ThorKeeps()
    {
        Thor.Purse.Hold(100);
        Runa.Purse.Hold(int.MaxValue - 40);

        await Type("give 100 coins runa", "Ok.", "Runa can't carry any more gold.");

        Assert.Equal(["Thor gives you 40 gold coins."], _runa.Lines());
        Assert.Equal(["Thor gives some gold to Runa."], _freya.Lines());
        Assert.Equal((60, int.MaxValue), (Thor.Purse.Coins, Runa.Purse.Coins));
    }

    [Fact]
    public async Task WhenRunasPurseIsFull_OnlyThorReadsOfIt()
    {
        Runa.Purse.Hold(int.MaxValue);

        await Type("give 100 coins runa", "Runa can't carry any more gold.");

        Assert.Empty(_runa.Lines());
        Assert.Empty(_freya.Lines());
        Assert.Equal((155, int.MaxValue), (Thor.Purse.Coins, Runa.Purse.Coins));
    }

    // ===== Blind =====

    [Fact]
    public async Task BlindRuna_ReadsOfSomeone_AndNothingOfWhatOthersAreGiven()
    {
        Blind(Runa);

        await Type("give 100 coins runa", "Ok.");
        Assert.Equal(["Someone gives you 100 gold coins."], _runa.Lines());

        await Type("give 5 coins orc", "Ok.");
        Assert.Empty(_runa.Lines());

        await Type("drop 50 coins", "You drop some gold.");
        Assert.Equal(["Someone drops some gold."], _runa.Lines());
    }

    [Fact]
    public async Task BlindThor_FindsNobodyToGiveTo()
    {
        Blind(Thor);

        await Type("give 100 coins runa", "No-one by that name here.");

        Assert.Equal((155, 0), (Thor.Purse.Coins, Runa.Purse.Coins));
    }

    // ===== Refused =====

    /// <summary>Thor has 55. Nothing changes, nobody else reads anything, and it costs no waiting.</summary>
    [Theory]
    [InlineData("drop 0 coins", "Heh heh heh.. we are jolly funny today, eh?")]
    [InlineData("drop 100 coins", "You don't have that many coins!")]
    [InlineData("drop 99999999999 coins", "You don't have that many coins!")]
    [InlineData("drop 99999999999999999999999999 coins", "You don't have that many coins!")]
    [InlineData("drop -5 coins", "You don't seem to have a -5 coins.")]
    [InlineData("drop 3 sword", "You don't seem to have a 3 sword.")]
    [InlineData("give", "Give what to who?")]
    [InlineData("give 100", "Give what to who?")]
    [InlineData("give 100 coins", "To who?")]
    [InlineData("give 100 coins to", "To who?")]
    [InlineData("give 100 runa", "To who?")]
    [InlineData("give sword", "To who?")]
    [InlineData("give 100 coins bob", "No-one by that name here.")]
    [InlineData("give 0 coins bob", "No-one by that name here.")]
    [InlineData("give sword bob", "No-one by that name here.")]
    [InlineData("give -5 coins runa", "No-one by that name here.")] // no number, so "coins" is who it is for
    [InlineData("give 100 coins thor", "What's the point of that?")]
    [InlineData("give 0 coins runa", "Heh heh heh ... we are jolly funny today, eh?")]
    [InlineData("give 100 coins runa", "You haven't got that many coins!")]
    [InlineData("give 99999999999 coins runa", "You haven't got that many coins!")]
    [InlineData("give coins runa", "You don't seem to have a coins.")]
    [InlineData("give 2 sword runa", "You can't give a number of things yet.")]
    public async Task WhatIsRefused_ChangesNothing(string typed, string read)
    {
        Thor.Purse.Hold(55);

        await Type(typed, read);

        Assert.Equal((55, 0, OrcsOwn), (Thor.Purse.Coins, Runa.Purse.Coins, _orc.Purse.Coins));
        Assert.Equal([_sword], Thor.Inventory);
        Assert.Empty(_floor);
        Assert.Equal(0, Thor.WaitState);
        Assert.Empty(_runa.Lines());
        Assert.Empty(_freya.Lines());
    }

    // ===== Helpers =====

    private async Task Type(string typed, params string[] read)
    {
        await _game.Type(_thor, typed);
        Assert.Equal(read, _thor.Lines());
    }

    private static void Blind(PlayerState who) => who.AddAffect(new Affect
    {
        Source = AffectSource.File(1), Name = "Blindness", DurationHours = 5, InvocationLevel = 10, Flag = Blindness.Flag
    });

    private static MobDefinition Definition(string name, string shortDescription, int gold) => new(
        100, name, shortDescription, "Someone is here.", "Desc", 5, "Animal", "None", new List<string>(),
        new StatBlock(10, 10, 10, 10, 10, 10), new List<string>(), 100, 40, 0, new List<MobAttack>(), null)
    {
        Gold = gold
    };
}

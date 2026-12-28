using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Commands;

/// <summary>
/// What a player and the room see when someone types "backstab" (legacy do_backstab, act.offensive.c:205).
/// </summary>
public sealed class BackstabCommandTests : IDisposable
{
    private const int Yard = 1;
    private const int Temple = 2;
    private const int Pit = 3;

    // The low roll passes every skill check; the high one fails them all
    private const int Lucky = 1;
    private const int Unlucky = 1000;

    private const string Slash = "slash";
    private const string Stab = "stab";
    private const string Pierce = "pierce"; // reads as a stab does, but is no good for this

    // 5 from the weapon and 1 from strength, times 2 at level 10
    private const int Damage = 12;

    private readonly List<IDisposable> _disposables = new();
    private readonly WorldState _world;
    private int _ids;

    public BackstabCommandTests()
    {
        var rooms = new[]
        {
            new RoomDefinition(Yard, "Yard", "Gravel.", new List<ExitDefinition>()),
            new RoomDefinition(Temple, "Temple", "Incense.", new List<ExitDefinition>(), RoomFlags.Lawful),
            new RoomDefinition(Pit, "Pit", "Blood.", new List<ExitDefinition>(), RoomFlags.PkOk)
        };
        _world = new WorldState(
            new WorldDefinition(rooms.ToDictionary(room => room.Id)),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            rooms.ToDictionary(room => room.Id, _ => new List<MobInstance>()),
            rooms.ToDictionary(room => room.Id, _ => new List<ObjectInstance>()),
            new List<ZoneDefinition>());
    }

    public void Dispose() => _disposables.ForEach(disposable => disposable.Dispose());

    [Theory]
    [InlineData("backstab guard")]
    [InlineData("bs guard")]
    public async Task Backstab_AGuard_HurtsTheGuard_StartsTheFight_AndWaitsThreeRounds(string line)
    {
        var game = Game(Lucky);
        var thief = Thief(game);
        var onlooker = Player(game, "Onlooker");
        var guard = Mob("guard");

        await game.Type(thief, line);

        Assert.Equal(new[] { $"You backstab a guard! [{Damage}]" }, thief.Lines());
        Assert.Equal(new[] { "Thief backstabs a guard!" }, onlooker.Lines());
        Assert.Equal(guard.MaxHitPoints - Damage, guard.HitPoints);
        Assert.Same(guard, thief.Context.Player.Fighting);
        Assert.Same(thief.Context.Player, guard.Fighting);
        Assert.Equal(3, thief.Context.Player.WaitState);
    }

    [Fact]
    public async Task Backstab_AndMissing_StartsTheFight_AndWaitsThreeRoundsToo()
    {
        var game = Game(Unlucky);
        var thief = Thief(game);
        var guard = Mob("guard");

        await game.Type(thief, "backstab guard");

        Assert.Equal(new[] { "You try to backstab a guard, but miss!" }, thief.Lines());
        Assert.Equal(guard.MaxHitPoints, guard.HitPoints);
        Assert.Same(guard, thief.Context.Player.Fighting);
        Assert.Equal(3, thief.Context.Player.WaitState);
    }

    [Theory]
    [InlineData(Lucky, "You backstab Rival! [12]", "Thief backstabs you! [12]", "Thief backstabs Rival!")]
    [InlineData(Unlucky, "You try to backstab Rival, but miss!", "Thief tries to backstab you, but misses!",
        "Thief tries to backstab Rival, but misses!")]
    public async Task Backstab_APlayer_IsSeenByTheVictimToo(int roll, string toThief, string toVictim, string toOthers)
    {
        var game = Game(roll);
        var thief = Thief(game, Pit);
        var rival = Player(game, "Rival", Pit);
        var onlooker = Player(game, "Onlooker", Pit);

        await game.Type(thief, "backstab rival");

        Assert.Equal(new[] { toThief }, thief.Lines());
        Assert.Equal(new[] { toVictim }, rival.Lines());
        Assert.Equal(new[] { toOthers }, onlooker.Lines());
    }

    /// <summary>Legacy looks at who you named first, then at your weapon.</summary>
    [Theory]
    [InlineData("backstab", "Backstab who?")]
    [InlineData("backstab nobody", "Backstab who?")]
    [InlineData("backstab thief", "How can you sneak up on yourself?")]
    [InlineData("backstab guard", "You need to wield a weapon to make it a success.")]
    public async Task Backstab_WithoutAWeapon_IsRefused(string line, string answer)
    {
        var game = Game(Lucky);
        var thief = Thief(game, weapon: null);
        var guard = Mob("guard");

        await game.Type(thief, line);

        AssertRefused(thief, guard, answer);
    }

    /// <summary>The weapon comes before the attack rules.</summary>
    [Theory]
    [InlineData(null, "You need to wield a weapon to make it a success.")]
    [InlineData(Slash, "Only piercing weapons can be used for backstabbing.")]
    [InlineData(Pierce, "Only piercing weapons can be used for backstabbing.")]
    [InlineData(Stab, "No.  You can't bring yourself to hurt someone here, in this place.")]
    public async Task Backstab_InALawfulRoom_IsRefused(string? weapon, string answer)
    {
        var game = Game(Lucky);
        var thief = Thief(game, Temple, weapon);
        var guard = Mob("guard", Temple);

        await game.Type(thief, "backstab guard");

        AssertRefused(thief, guard, answer);
    }

    [Fact]
    public async Task Backstab_APlayer_IsRefused_OutsideAPlayerKillingRoom()
    {
        var game = Game(Lucky);
        var thief = Thief(game);
        var rival = Player(game, "Rival");

        await game.Type(thief, "backstab rival");

        AssertRefused(thief, rival.Context.Player, "Player killing is not allowed.");
        Assert.Empty(rival.Lines());
    }

    /// <summary>The attack rules come before the victim's alertness.</summary>
    [Theory]
    [InlineData(Yard, "You can't backstab a fighting person, too alert!")]
    [InlineData(Temple, "No.  You can't bring yourself to hurt someone here, in this place.")]
    public async Task Backstab_SomeoneInAFight_IsRefused(int room, string answer)
    {
        var game = Game(Lucky);
        var thief = Thief(game, room);
        var other = Player(game, "Other", room);
        var guard = Mob("guard", room);
        guard.Fighting = other.Context.Player;

        await game.Type(thief, "backstab guard");

        Assert.Equal(new[] { answer }, thief.Lines());
        Assert.Equal(guard.MaxHitPoints, guard.HitPoints);
        Assert.Null(thief.Context.Player.Fighting);
        Assert.Equal(0, thief.Context.Player.WaitState);
    }

    /// <summary>The second position is that of someone who stood up again after being knocked down in the fight.</summary>
    [Theory]
    [InlineData("backstab guard", Position.Fighting)]
    [InlineData("backstab orc", Position.Fighting)]
    [InlineData("backstab nobody", Position.Fighting)]
    [InlineData("backstab orc", Position.Standing)]
    public async Task Backstab_WhileFighting_IsRefused_WhoeverIsNamed(string line, Position position)
    {
        var game = Game(Lucky);
        var thief = Thief(game);
        var guard = Mob("guard");
        var orc = Mob("orc");
        thief.Context.Player.Fighting = guard;
        thief.Context.Player.Position = position;
        guard.Fighting = thief.Context.Player;

        await game.Type(thief, line);

        Assert.Equal(new[] { "No way!  You're fighting for your life!" }, thief.Lines());
        Assert.Equal(guard.MaxHitPoints, guard.HitPoints);
        Assert.Equal(orc.MaxHitPoints, orc.HitPoints);
        Assert.Null(orc.Fighting);
        Assert.Equal(0, thief.Context.Player.WaitState);
    }

    [Theory]
    [InlineData(Position.Sitting, "Maybe you should get on your feet first?")]
    [InlineData(Position.Resting, "Nah... You feel too relaxed to do that..")]
    [InlineData(Position.Sleeping, "In your dreams, or what?")]
    [InlineData(Position.Stunned, "All you can do right now is think about the stars!")]
    public async Task Backstab_OffYourFeet_IsRefused(Position position, string answer)
    {
        var game = Game(Lucky);
        var thief = Thief(game);
        thief.Context.Player.Position = position;
        var guard = Mob("guard");

        await game.Type(thief, "backstab guard");

        AssertRefused(thief, guard, answer);
    }

    [Fact]
    public async Task Backstab_WithoutTheSkill_IsRefused()
    {
        var game = Game(Lucky);
        var thief = Thief(game);
        thief.Context.Player.SetSkill(new SkillId(315), 0);
        var guard = Mob("guard");

        await game.Type(thief, "backstab guard");

        AssertRefused(thief, guard, "You don't know how to backstab.");
    }

    private static void AssertRefused(TestConnection thief, ICombatant victim, string answer)
    {
        Assert.Equal(new[] { answer }, thief.Lines());
        Assert.Equal(victim.MaxHitPoints, victim.HitPoints);
        Assert.Null(victim.Fighting);
        Assert.Null(thief.Context.Player.Fighting);
        Assert.Equal(0, thief.Context.Player.WaitState);
    }

    private TestGame Game(int roll)
    {
        var game = new TestGame(_world, new FixedRandom(roll));
        _disposables.Add(game);
        return game;
    }

    private TestConnection Thief(TestGame game, int room = Yard, string? weapon = Stab)
    {
        var thief = Player(game, "Thief", room);
        thief.Context.Player.SetSkill(new SkillId(315), 100);
        if (weapon is { } damageType)
        {
            thief.Context.Player.Equip(new ObjectInstance(1, new ObjectDefinition(
                1, "blade", "a blade", "A blade is here.", "Desc", "Weapon",
                new List<string> { "Take", "Wield" }, new List<string>(),
                new ObjectDetails { Weapon = new ObjectWeapon(5, 1, DamageType.Find(damageType)!, 10) },
                new List<int>(), 1, 10, new List<IStatModifier>())), EquipmentSlot.Wield);
        }

        return thief;
    }

    private TestConnection Player(TestGame game, string name, int room = Yard)
    {
        var connection = game.Connect(
            new PlayerState(++_ids, name, room, level: 10, "warrior", "human", sex: Sex.Male)
            {
                MaxHitPoints = 100, HitPoints = 100
            });
        _disposables.Insert(0, connection);
        return connection;
    }

    private MobInstance Mob(string name, int room = Yard)
    {
        var mob = new MobInstance(++_ids, new MobDefinition(
            100, name, name == "orc" ? "an orc" : $"a {name}", "Someone is here.", "Desc", 5, "Human", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 100, 0, new List<MobAttack>(), null));
        _world.Population.Enter(mob, room);
        return mob;
    }
}

using EliteMud.Application.Commands;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Commands;

/// <summary>
/// What a player and the room see when someone types "bash" (docs/intents/04-bash-is-one-command.md, legacy do_bash).
/// Lines go through the real parser and router with the server's own command registration: "bash" was once declared
/// twice, and the one that attacks was never reached.
/// </summary>
public sealed class BashCommandTests : IDisposable
{
    private const int Yard = 1;
    private const int Vault = 2;
    private const int Temple = 3;
    private const int Pit = 4;
    private const int Cell = 5;
    private const int MobVnum = 100;

    // The low roll passes every skill check; the high one fails them all, and hurts the most
    private const int Lucky = 1;
    private const int Unlucky = 1000;

    private static readonly string[] BashedTheGuard =
        ["You easily bash a guard.", "Your bash at a guard sends it sprawling! [10]"];

    private static readonly string[] MissedTheGuard =
    [
        "You try to bash a guard but kiss the ground instead.",
        "As a guard avoids your bash, you topple over and fall to the ground!"
    ];

    private static readonly string[] BashedRival =
        ["You easily bash Rival.", "Your bash at Rival sends him sprawling! [10]"];

    private readonly List<IDisposable> _disposables = new();
    private readonly WorldState _world;
    private int _ids;

    public BashCommandTests()
    {
        var rooms = new[]
        {
            new RoomDefinition(Yard, "Yard", "Gravel.", new[]
            {
                Door(Direction.North, Vault, keyword: "door"),
                Door(Direction.East, Vault, keyword: "gate", "Bashproof"),
                new ExitDefinition(Direction.South, Temple),
                new ExitDefinition(Direction.Up, Temple, Keywords: new[] { "stair" }),
                Door(Direction.West, Cell, keyword: null)
            }),
            new RoomDefinition(Vault, "Vault", "Gold.", new[] { Door(Direction.South, Yard, keyword: "door south") }),
            new RoomDefinition(Temple, "Temple", "Incense.", new List<ExitDefinition>(), RoomFlags.Lawful),
            new RoomDefinition(Pit, "Pit", "Blood.",
                Enum.GetValues<Direction>().Select(d => new ExitDefinition(d, Vault)).ToList(), RoomFlags.PkOk),
            new RoomDefinition(Cell, "Cell", "Damp.", new[] { Door(Direction.East, Yard, keyword: null) })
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

    // ===== Scenario 1: character first =====

    [Fact]
    public async Task Bash_AGuard_KnocksTheGuardDown()
    {
        var game = Game(Lucky);
        var basher = Basher(game);
        var onlooker = Player(game, "Onlooker");
        var guard = Mob("guard");

        await game.Type(basher, "bash guard");

        Assert.Equal(BashedTheGuard, basher.Lines());
        Assert.Equal(
            new[] { "Basher easily bashes a guard.", "Basher sends a guard sprawling with a powerful bash!" },
            onlooker.Lines());
        Assert.Equal(Position.Sitting, guard.Position);
        Assert.Equal(guard.MaxHitPoints - 10, guard.HitPoints);
        Assert.Same(guard, basher.Context.Player.Fighting);
        Assert.Same(basher.Context.Player, guard.Fighting);
        Assert.Equal(2, basher.Context.Player.WaitState);
    }

    [Fact]
    public async Task Bash_AGuard_AndFailing_KnocksTheBasherDown()
    {
        var game = Game(Unlucky);
        var basher = Basher(game);
        var onlooker = Player(game, "Onlooker");
        var guard = Mob("guard");

        await game.Type(basher, "bash guard");

        Assert.Equal(MissedTheGuard, basher.Lines());
        Assert.Equal(
            new[]
            {
                "Basher tries to bash a guard but ends up eating dirt.",
                "A guard avoids being bashed by Basher who loses his balance and falls!"
            },
            onlooker.Lines());
        Assert.Equal(Position.Sitting, basher.Context.Player.Position);
        Assert.Equal(Position.Standing, guard.Position);
        Assert.Equal(guard.MaxHitPoints, guard.HitPoints);
        Assert.Same(basher.Context.Player, guard.Fighting);
        Assert.Equal(2, basher.Context.Player.WaitState);
    }

    /// <summary>Legacy rolls for anyone: without the skill you always end up on the ground.</summary>
    [Fact]
    public async Task Bash_WithoutTheSkill_AlwaysFails()
    {
        var game = Game(Lucky);
        var basher = Basher(game);
        basher.Context.Player.SetSkill(new SkillId(324), 0);
        Mob("guard");

        await game.Type(basher, "bash guard");

        Assert.Equal(MissedTheGuard, basher.Lines());
    }

    [Fact]
    public async Task Bash_ANameBothACharacterAndADoorHave_IsTheCharacter()
    {
        var game = Game(Lucky);
        var basher = Basher(game);
        var keeper = Mob("keeper door");

        await game.Type(basher, "bash door");

        Assert.Equal(Position.Sitting, keeper.Position);
        Assert.True(_world.IsExitClosed(Yard, Direction.North));
    }

    /// <summary>Legacy isname compares whole words, so a doorman doesn't get in the way of a door.</summary>
    [Fact]
    public async Task Bash_ADoor_DoesNotHitAMobWhoseNameOnlyStartsTheSame()
    {
        var game = Game(Lucky);
        var basher = Basher(game);
        var doorman = Mob("doorman");

        await game.Type(basher, "bash door");

        Assert.Null(doorman.Fighting);
        Assert.False(_world.IsExitClosed(Yard, Direction.North));
    }

    [Fact]
    public async Task Bash_ANumberedName_CountsTheMatches()
    {
        var game = Game(Lucky);
        var basher = Basher(game);
        Mob("guard");
        Mob("guard");
        var second = _world.Population.MobsIn(Yard)[1];

        await game.Type(basher, "bash 2.guard");

        Assert.Same(second, basher.Context.Player.Fighting);
    }

    /// <summary>A number too big to count to is no number, as in "abc.guard"; it used to throw.</summary>
    [Fact]
    public async Task Bash_AnAbsurdlyNumberedName_FindsNobody()
    {
        var game = Game(Lucky);
        var basher = Basher(game);
        var guard = Mob("guard");

        await game.Type(basher, "bash 2147483648.guard");

        Assert.Equal(new[] { "I see no 2147483648.guard here." }, basher.Lines());
        Assert.Null(guard.Fighting);
    }

    [Theory]
    [InlineData("bash guard")]
    [InlineData("bash north")]
    [InlineData("bash nobody")]
    [InlineData("bash")]
    public async Task Bash_WithoutAShield_IsRefused_WhateverTheTarget(string line)
    {
        var game = Game(Lucky);
        var basher = Player(game, "Basher");
        var guard = Mob("guard");

        await game.Type(basher, line);

        Assert.Equal(new[] { "You need to have a shield, to bash something." }, basher.Lines());
        Assert.Null(guard.Fighting);
        Assert.True(_world.IsExitClosed(Yard, Direction.North));
    }

    [Theory]
    [InlineData(Position.Sitting, "Maybe you should get on your feet first?")]
    [InlineData(Position.Resting, "Nah... You feel too relaxed to do that..")]
    [InlineData(Position.Sleeping, "In your dreams, or what?")]
    [InlineData(Position.Stunned, "All you can do right now is think about the stars!")]
    public async Task Bash_OffYourFeet_IsRefused(Position position, string answer)
    {
        var game = Game(Lucky);
        var basher = Basher(game);
        basher.Context.Player.Position = position;

        await game.Type(basher, "bash door");

        Assert.Equal(new[] { answer }, basher.Lines());
        Assert.True(_world.IsExitClosed(Yard, Direction.North));
    }

    [Fact]
    public async Task Bash_Yourself_IsRefused()
    {
        var game = Game(Lucky);
        var basher = Basher(game);

        await game.Type(basher, "bash basher");

        Assert.Equal(new[] { "Aren't we funny today..." }, basher.Lines());
        Assert.Null(basher.Context.Player.Fighting);
    }

    [Fact]
    public async Task Bash_InALawfulRoom_IsRefused()
    {
        var game = Game(Lucky);
        var basher = Basher(game, Temple);
        var guard = Mob("guard", Temple);

        await game.Type(basher, "bash guard");

        Assert.Equal(
            new[] { "No.  You can't bring yourself to hurt someone here, in this place." }, basher.Lines());
        Assert.Null(guard.Fighting);
    }

    [Fact]
    public async Task Bash_APlayer_IsRefused_OutsideAPlayerKillingRoom()
    {
        var game = Game(Lucky);
        var basher = Basher(game);
        var rival = Player(game, "Rival");

        await game.Type(basher, "bash rival");

        Assert.Equal(new[] { "Player killing is not allowed." }, basher.Lines());
        Assert.Null(rival.Context.Player.Fighting);
        Assert.Empty(rival.Lines());
    }

    /// <summary>Legacy pkok_check lets a fight that is already going on continue.</summary>
    [Fact]
    public async Task Bash_APlayerWhoFightsYou_IsAllowed()
    {
        var game = Game(Lucky);
        var basher = Basher(game);
        var rival = Player(game, "Rival");
        rival.Context.Player.Fighting = basher.Context.Player;

        await game.Type(basher, "bash riv");

        Assert.Equal(BashedRival, basher.Lines());
        Assert.Equal(new[] { "Basher sends you sprawling with a powerful bash! [10]" }, rival.Lines());
    }

    /// <summary>There are ways out, but nobody flees from the ground.</summary>
    [Fact]
    public async Task Bash_APlayerBelowTheirWimpy_LeavesThemOnTheGround()
    {
        var game = Game(Lucky);
        var basher = Basher(game, Pit);
        var rival = Player(game, "Rival", Pit);
        rival.Context.Player.WimpyLevel = 1000;

        await game.Type(basher, "bash rival");

        Assert.Equal(
            new[]
            {
                "Basher sends you sprawling with a powerful bash! [10]",
                "You wimp out, and attempt to flee!",
                "You are in pretty bad shape, unable to flee!"
            },
            rival.Lines());
        Assert.Equal(BashedRival, basher.Lines());
        Assert.Equal((Pit, Position.Sitting), (rival.Context.Player.RoomId, rival.Context.Player.Position));
    }

    // ===== Scenario 2: then a door =====

    [Theory]
    [InlineData("bash door")]
    [InlineData("bash door north")]
    [InlineData("bash DOOR n")]
    [InlineData("bash the door to the north")]
    public async Task Bash_ADoor_BreaksBothSides_AndBothRoomsSeeIt(string line)
    {
        var game = Game(Lucky);
        var basher = Basher(game);
        var onlooker = Player(game, "Onlooker");
        var inside = Player(game, "Inside", Vault);
        _world.SetDoorState(Yard, Direction.North, isClosed: true, isLocked: true);

        await game.Type(basher, line);

        Assert.Equal(new[] { "*smash*" }, basher.Lines());
        Assert.Equal(new[] { "Basher bashes down the door." }, onlooker.Lines());
        Assert.Equal(new[] { "The door is bashed down from the other side." }, inside.Lines());
        foreach (var side in new[]
                 {
                     _world.GetDoorState(Yard, Direction.North)!, _world.GetDoorState(Vault, Direction.South)!
                 })
        {
            Assert.True(side is { IsBroken: true, IsClosed: false, IsLocked: false });
        }
    }

    /// <summary>Legacy find_door takes the first word for the door's name, even when it is a direction.</summary>
    [Fact]
    public async Task Bash_OnlyADirection_FindsADoorNamedThat_AndNoOther()
    {
        var game = Game(Lucky);
        var basher = Basher(game);
        var inside = Basher(game, Vault);

        await game.Type(basher, "bash north");
        Assert.Equal(new[] { "I see no north here." }, basher.Lines());
        Assert.True(_world.IsExitClosed(Yard, Direction.North));

        await game.Type(inside, "bash south");
        Assert.Equal(new[] { "*smash*" }, inside.Lines());
        Assert.False(_world.IsExitClosed(Yard, Direction.North));
    }

    /// <summary>With a direction, legacy takes any name for a door that has none.</summary>
    [Fact]
    public async Task Bash_ADoorWithoutAName_TakesADirection()
    {
        var game = Game(Lucky);
        var basher = Basher(game);
        var onlooker = Player(game, "Onlooker");
        var inside = Player(game, "Inside", Cell);

        await game.Type(basher, "bash west");
        await game.Type(basher, "bash anything west");

        Assert.Equal(new[] { "I see no west here.", "*smash*" }, basher.Lines());
        Assert.Equal(new[] { "Basher bashes down the door." }, onlooker.Lines());
        Assert.Equal(new[] { "A door is bashed down." }, inside.Lines());
    }

    [Fact]
    public async Task Bash_ABashproofDoor_NeverBreaks()
    {
        var game = Game(Lucky);
        var basher = Basher(game);

        await game.Type(basher, "bash gate");

        Assert.Equal(new[] { "You bounce off the door." }, basher.Lines());
        Assert.True(_world.IsExitClosed(Yard, Direction.East));
    }

    [Fact]
    public async Task Bash_ADoor_AndFailing_Hurts_AndTheRoomSeesNothing()
    {
        var game = Game(Unlucky);
        var basher = Basher(game);
        var onlooker = Player(game, "Onlooker");

        await game.Type(basher, "bash door");

        Assert.Equal(new[] { "You bounce off the door." }, basher.Lines());
        Assert.Empty(onlooker.Lines());
        Assert.Equal(75, basher.Context.Player.HitPoints);
        Assert.True(_world.IsExitClosed(Yard, Direction.North));
    }

    [Theory]
    [InlineData(25, true)]
    [InlineData(26, false)]
    public async Task Bash_ADoor_TakesMoreThan25HitPoints(short hitPoints, bool closed)
    {
        var game = Game(Lucky);
        var basher = Basher(game);
        basher.Context.Player.HitPoints = hitPoints;

        await game.Type(basher, "bash door");

        Assert.Equal(new[] { closed ? "You feel too weak to bash the door down" : "*smash*" }, basher.Lines());
        Assert.Equal(closed, _world.IsExitClosed(Yard, Direction.North));
    }

    [Fact]
    public async Task Bash_ABrokenDoor_OrAnOpenOne_IsPointless()
    {
        var game = Game(Lucky);
        var basher = Basher(game);
        _world.BreakDoor(Yard, Direction.North);
        _world.SetDoorState(Yard, Direction.West, isClosed: false, isLocked: false);

        await game.Type(basher, "bash door");
        await game.Type(basher, "bash it west");

        Assert.Equal(new[] { "Heck.. it's already broken!", "Heck.. it ain't even closed!" }, basher.Lines());
    }

    [Theory]
    [InlineData("bash stair", "That's absurd.")]
    [InlineData("bash anything south", "That's absurd.")]
    [InlineData("bash door down", "I really don't see how you can close anything there.")]
    [InlineData("bash wooden door", "That's not a direction.")]
    [InlineData("bash gate north", "I see no gate there.")]
    [InlineData("bash Nobody", "I see no nobody here.")]
    [InlineData("bash do", "I see no do here.")]
    [InlineData("bash", "I see no  here.")]
    public async Task Bash_SomethingThatIsNoDoor_SaysSo(string line, string answer)
    {
        var game = Game(Lucky);
        var basher = Basher(game);

        await game.Type(basher, line);

        Assert.Equal(new[] { answer }, basher.Lines());
    }

    // ===== Scenario 3: fighting wins =====

    [Theory]
    [InlineData("bash north")]
    [InlineData("bash bystander")]
    [InlineData("bash")]
    public async Task Bash_InAFight_HitsTheOpponent_WhateverIsTyped(string line)
    {
        var game = Game(Lucky);
        var basher = Basher(game);
        var bystander = Mob("bystander");
        var guard = Mob("guard");
        basher.Context.Player.Fighting = guard;
        basher.Context.Player.Position = Position.Fighting;
        guard.Fighting = basher.Context.Player;

        await game.Type(basher, line);

        Assert.Equal(BashedTheGuard, basher.Lines());
        Assert.Equal(Position.Sitting, guard.Position);
        Assert.Null(bystander.Fighting);
        Assert.True(_world.IsExitClosed(Yard, Direction.North));
    }

    /// <summary>
    /// Leaving a room ends the leaver's fight; the one left behind only notices at the next combat round.
    /// </summary>
    [Fact]
    public async Task Bash_AnOpponentWhoHasLeft_IsRefused_AndHurtsNobody()
    {
        var game = Game(Lucky);
        var basher = Basher(game, Pit);
        var rival = Player(game, "Rival", Pit);
        basher.Context.Player.Fighting = rival.Context.Player;
        _world.Population.Move(rival.Context.Player, Vault);

        await game.Type(basher, "bash");

        Assert.Equal(new[] { "They aren't here." }, basher.Lines());
        Assert.Empty(rival.Lines());
        Assert.Equal(100, rival.Context.Player.HitPoints);
        Assert.Null(rival.Context.Player.Fighting);
        Assert.Equal(0, basher.Context.Player.WaitState);
    }

    // ===== A mob gets the same answers as a player =====

    [Theory]
    [InlineData("basher")]
    [InlineData("north")]
    public void Bash_ByAMobWithoutAShield_IsRefused(string argument)
    {
        var game = Game(Lucky);
        var basher = Basher(game);
        var guard = Mob("guard");
        guard.SetProficiency(new SkillId(324), 100);

        Assert.Equal("You need to have a shield, to bash something.\n", game.Run<BashCommand>(guard, argument));

        Assert.Empty(basher.Lines());
        Assert.Null(basher.Context.Player.Fighting);
        Assert.True(_world.IsExitClosed(Yard, Direction.North));
    }

    [Fact]
    public void Bash_ByAMobWithAShieldAndTheSkill_HitsAPlayer()
    {
        var game = Game(Lucky);
        var victim = Player(game, "Runa");
        var guard = Mob("guard");
        guard.SetProficiency(new SkillId(324), 100);
        guard.Equip(Shield(), EquipmentSlot.Shield);

        game.Run<BashCommand>(guard, "runa");

        Assert.Contains(victim.Lines(), line => line.StartsWith("A guard sends you sprawling with a powerful bash!"));
        Assert.Same(guard, victim.Context.Player.Fighting);
        Assert.True(victim.Context.Player.HitPoints < 100);
    }

    private TestGame Game(int roll)
    {
        var game = new TestGame(_world, new FixedRandom(roll));
        _disposables.Add(game);
        return game;
    }

    /// <summary>Someone with a shield and the skill, as good as it gets.</summary>
    private TestConnection Basher(TestGame game, int room = Yard)
    {
        var basher = Player(game, "Basher", room);
        basher.Context.Player.SetSkill(new SkillId(324), 100);
        basher.Context.Player.Equip(Shield(), EquipmentSlot.Shield);
        return basher;
    }

    private static ObjectInstance Shield() => new(1, new ObjectDefinition(
        1, "shield", "a shield", "A shield is here.", "Desc", "Armor",
        new List<string> { "Take", "Shield" }, new List<string>(), null, new List<int>(), 1, 10,
        new List<IStatModifier>()));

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

    private MobInstance Mob(string keywords, int room = Yard)
    {
        var mob = new MobInstance(++_ids, new MobDefinition(
            MobVnum, keywords, $"a {keywords.Split(' ')[0]}", "Someone is here.", "Desc", 5, "Human", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 100, 0, new List<MobAttack>(), null));
        _world.Population.Enter(mob, room);
        return mob;
    }

    private static ExitDefinition Door(Direction direction, int to, string? keyword, params string[] flags) =>
        new(direction, to, null, keyword == null ? new List<string>() : keyword.Split(' '),
            flags.Concat(new[] { "IsDoor", "Closed" }).ToList());
}

using System.Reflection;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server.Adapters.Commands.Shared;
using EliteMud.Tests.Ai;

namespace EliteMud.Tests.Server;

/// <summary>
/// What a player types during a wait runs when the wait is over (docs/intents/10-typed-during-wait.md). Legacy takes
/// one line per pulse from each connection whose wait has run out (comm.c:409); looking and talking don't wait here.
/// </summary>
public sealed class TypedDuringWaitTests : IDisposable
{
    private const int Yard = 1;
    private const int Hall = 2;
    private const string TypedTooMuch = "You have typed too much; that line was dropped.";

    private readonly WorldState _world;
    private readonly TestGame _game;
    private readonly TestConnection _player;
    private int _ids;

    public TypedDuringWaitTests()
    {
        _world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition>
            {
                [Yard] = new(Yard, "Yard", "Gravel.", [new ExitDefinition(Direction.North, Hall)]),
                [Hall] = new(Hall, "Hall", "Stone.", [new ExitDefinition(Direction.South, Yard)])
            }),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            new Dictionary<int, List<MobInstance>> { [Yard] = [], [Hall] = [] },
            new Dictionary<int, List<ObjectInstance>> { [Yard] = [], [Hall] = [] },
            new List<ZoneDefinition>());
        _game = new TestGame(_world, new FixedRandom(1));
        var player = new PlayerState(++_ids, "Kicker", Yard, level: 10, "warrior", "human", sex: 1)
        {
            MaxHitPoints = 100, HitPoints = 100
        };
        player.SetSkill(new SkillId(323), 100);
        _player = _game.Connect(player);
    }

    private PlayerState Player => _player.Context.Player;

    public void Dispose()
    {
        _player.Dispose();
        _game.Dispose();
    }

    // ===== 1. What is typed during a wait runs when it is over, in order =====

    [Fact]
    public async Task WhatIsTypedDuringAWait_RunsWhenItIsOver_InOrder()
    {
        Player.Wait(CombatConstants.WaitStates.Bash);
        _game.Queue(_player, "north");
        _game.Queue(_player, "south");

        await _game.Pulse();
        WaitARound();
        await _game.Pulse();
        Assert.Equal(Yard, Player.RoomId);
        Assert.Empty(_player.Lines());

        WaitARound();
        await _game.Pulse();
        Assert.Equal(Hall, Player.RoomId);

        await _game.Pulse();
        Assert.Equal(Yard, Player.RoomId);
        Assert.DoesNotContain(_player.Lines(), line => line.Contains("must wait"));
    }

    // ===== 2. One line per pulse, and a new wait holds the rest =====

    [Fact]
    public async Task OneLinePerPulse_AndANewWaitHoldsTheRest()
    {
        var guard = Mob("guard");
        Player.Wait(1);
        _game.Queue(_player, "kick guard");
        _game.Queue(_player, "north");

        WaitARound();
        await _game.Pulse();
        Assert.Equal(["Your kick hits a guard [5]"], _player.Lines());
        Assert.Equal(guard.MaxHitPoints - 5, guard.HitPoints);
        Assert.Equal(CombatConstants.WaitStates.Kick, Player.WaitState);

        for (var round = 0; round < CombatConstants.WaitStates.Kick; round++)
        {
            await _game.Pulse();
            Assert.Empty(_player.Lines());
            WaitARound();
        }

        await _game.Pulse();
        Assert.Equal(["You are fighting!"], _player.Lines());
    }

    // ===== 3. Looking and talking don't wait, and go ahead of the queue =====

    [Fact]
    public async Task LookingAndTalking_DontWait_AndGoAheadOfTheQueue()
    {
        var guard = Mob("guard");
        Player.Wait(CombatConstants.WaitStates.Bash);
        _game.Queue(_player, "kick guard");
        _game.Queue(_player, "say help!");
        _game.Queue(_player, "score");

        await _game.Pulse();
        var lines = _player.Lines();
        Assert.Equal("You say, 'help!'.", lines[0]);
        Assert.Contains(lines, line => line.StartsWith("You have scored"));
        Assert.Equal(guard.MaxHitPoints, guard.HitPoints);

        WaitARound();
        WaitARound();
        await _game.Pulse();
        Assert.Equal(["Your kick hits a guard [5]"], _player.Lines());
    }

    [Fact]
    public async Task AnAliasForSay_DoesntWaitEither()
    {
        await _game.Type(_player, "alias h say help!");
        _player.Lines();
        Player.Wait(1);

        _game.Queue(_player, "h");
        await _game.Pulse();

        Assert.Equal(["You say, 'help!'."], _player.Lines());
    }

    // ===== 4. The command says it, not a list =====

    [Fact]
    public void ExactlyTheseCommands_DontWait()
    {
        var duringWait = typeof(CommandRouter).Assembly.GetTypes()
            .Concat(typeof(CommandAttribute).Assembly.GetTypes())
            .Select(type => type.GetCustomAttribute<CommandAttribute>())
            .Where(attribute => attribute is { DuringWait: true })
            .Select(attribute => attribute!.Name)
            .Order(StringComparer.Ordinal);

        Assert.Equal(
            [
                "affects", "consider", "emote", "equipment", "examine", "gossip", "inventory", "look", "reply", "say",
                "score", "shout", "skills", "spells", "stat", "tell", "who"
            ],
            duringWait);
    }

    // ===== 5. At most 50 lines wait =====

    [Fact]
    public async Task AtMost50Lines_Wait_AndThe51stIsDropped()
    {
        Player.Wait(1);
        for (var line = 0; line < 51; line++)
        {
            _game.Queue(_player, "dance");
        }

        Assert.Equal([TypedTooMuch], _player.Lines());

        WaitARound();
        for (var pulse = 0; pulse < 51; pulse++)
        {
            await _game.Pulse();
        }

        var lines = _player.Lines();
        Assert.Equal(50, lines.Count);
        Assert.All(lines, line => Assert.StartsWith("Unknown command", line));
    }

    // ===== 6. quit and leaving =====

    [Fact]
    public async Task AQueuedQuit_RunsWhenTheWaitIsOver_AndEndsTheSession()
    {
        Player.Wait(1);
        _game.Queue(_player, "quit");
        _game.Queue(_player, "north");

        await _game.Pulse();
        Assert.Empty(_player.Lines());
        Assert.False(_player.Context.Ended.IsCancellationRequested);

        WaitARound();
        await _game.Pulse();
        Assert.Equal(["Goodbye!"], _player.Lines());
        Assert.True(_player.Context.Ended.IsCancellationRequested);

        await _game.Pulse();
        Assert.Equal(Yard, Player.RoomId);
        Assert.Empty(_player.Lines());
        Assert.Equal("north", _player.Context.Input.TakeFirst()); // kept, for the main menu
    }

    [Fact]
    public async Task APlayerWhoLeaves_LeavesTheirLinesBehind()
    {
        Player.Wait(1);
        _game.Queue(_player, "north");

        _game.Leave(_player);
        WaitARound();
        await _game.Pulse();

        Assert.Equal(Yard, Player.RoomId);
        Assert.Empty(_player.Lines());
    }

    /// <summary>The session has stopped reading but waits for the gate to leave: a pulse may still come first.</summary>
    [Fact]
    public async Task ADisconnectedPlayer_RunsNothingTheyQueued_WhileTheyLeave()
    {
        _game.Queue(_player, "north");

        _player.Context.End();
        await _game.Pulse();

        Assert.Equal(Yard, Player.RoomId);
        Assert.Empty(_player.Lines());
    }

    // ===== 7. Waits add up =====

    [Fact]
    public async Task Waits_AddUp()
    {
        Mob("guard");
        await _game.Type(_player, "kick guard");
        Assert.Equal(3, Player.WaitState);

        Player.Wait(1);

        Assert.Equal(4, Player.WaitState);
    }

    // ===== What must stay the same =====

    [Fact]
    public async Task WithoutAWait_ALineRunsAtTheNextPulse()
    {
        _game.Queue(_player, "north");
        Assert.Equal(Yard, Player.RoomId);

        await _game.Pulse();

        Assert.Equal(Hall, Player.RoomId);
    }

    /// <summary>What each combat round does to a player's wait (<see cref="PlayerState.DecrementWaitState"/>).</summary>
    private void WaitARound() => Player.DecrementWaitState();

    private MobInstance Mob(string name)
    {
        var mob = new MobInstance(++_ids, new MobDefinition(
            100, name, $"a {name}", "Someone is here.", "Desc", 5, "Human", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 100, 0, new List<MobAttack>(), null));
        _world.Population.Enter(mob, Yard);
        return mob;
    }
}

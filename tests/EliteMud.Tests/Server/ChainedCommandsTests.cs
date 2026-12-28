using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Ai;

namespace EliteMud.Tests.Server;

/// <summary>
/// Several commands on one line, with ;, and in an alias, with &amp; (docs/intents/13-chained-commands.md; legacy
/// process_multi_commands, interpreter.c:767, and the game loop, comm.c:405). The first part runs at once, the second at
/// the next pulse and the others 3 pulses apart, once the wait is over; a newly typed line runs first and throws the rest
/// away.
/// </summary>
public sealed class ChainedCommandsTests : IDisposable
{
    private const int Yard = 1;
    private const int Hall = 2;
    private const int KickRounds = 3;
    private const int BashRounds = 2;
    private const string Usage = "alias [SHORT] [REPLACE]  or  alias clear";
    private const string Kicked = "Your boots need polishing again -- blood all over... [5]";

    private static readonly string[] Bashed =
        ["You easily bash a guard.", "Your bash at a guard sends it sprawling! [10]"];

    private readonly WorldState _world;
    private readonly TestGame _game;
    private readonly TestConnection _player;
    private readonly MobInstance _guard;
    private int _ids;

    public ChainedCommandsTests()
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
        var player = new PlayerState(++_ids, "Kicker", Yard, level: 10, "warrior", "human", sex: Sex.Male)
        {
            MaxHitPoints = 100, HitPoints = 100
        };
        player.SetSkill(new SkillId(323), 100);
        player.SetSkill(new SkillId(324), 100);
        player.Equip(new ObjectInstance(++_ids, new ObjectDefinition(
            900, "shield", "a shield", "A shield is here.", "Desc", "Armor",
            new List<string> { "Take", "Shield" }, new List<string>(), null, new List<int>(), 1, 10,
            new List<IStatModifier>())), EquipmentSlot.Shield);
        _player = _game.Connect(player);
        _guard = Mob("guard", hitPoints: 1000);
    }

    private PlayerState Player => _player.Context.Player;

    public void Dispose()
    {
        _player.Dispose();
        _game.Dispose();
    }

    // ===== 1. Several commands on one line =====

    [Fact]
    public async Task SeveralCommands_OnOneLine_TheSecondAtTheNextPulse_TheOthers3PulsesApart()
    {
        await _game.Type(_player, "north;look;score");
        Assert.Equal(Hall, Player.RoomId);
        _player.Lines();

        await _game.Pulse();
        Assert.Contains("Stone.", _player.Lines());

        await Pulses(2);
        Assert.Empty(_player.Lines());

        await _game.Pulse();
        Assert.Contains(_player.Lines(), line => line.StartsWith("You have scored"));
    }

    [Fact]
    public async Task SemicolonsInARow_CountAsOne_AndOneAtTheEnd_AddsNothing()
    {
        await _game.Type(_player, "north;;;south;");
        Assert.Equal(Hall, Player.RoomId);

        await Pulses(3);
        Assert.Equal(Yard, Player.RoomId);
        _player.Lines();

        await Pulses(10);
        Assert.Empty(_player.Lines());
    }

    // ===== 2. & in an alias =====

    [Fact]
    public async Task AnAlias_HoldsSeveralCommands_WithAmpersand_ShownAsSemicolon()
    {
        Assert.Equal(["Ok - kb = kick guard;bash guard"], await Type("alias kb kick guard&bash guard"));
        Assert.Equal(["        kb = [kick guard;bash guard]"], await Type("alias"));

        await KicksThenBashes("kb");
    }

    [Fact]
    public async Task AnAliasWithSeveralCommands_TakesWhatFollows_AtEachPercent()
    {
        await Type("alias kb kick %&bash %");

        await KicksThenBashes("kb guard");
    }

    // ===== 3. The rest waits like anything else =====

    [Fact]
    public async Task TheRest_WaitsUntilTheWaitIsOver()
    {
        Assert.Equal(Bashed, await Type("bash guard;kick guard"));

        await WaitOut(BashRounds);
        Assert.Equal([Kicked], _player.Lines());
    }

    [Fact]
    public async Task TheRest_NeverRunsDuringAWait_NotEvenASay()
    {
        await Type("kick guard;say hi");

        await WaitOut(KickRounds);
        Assert.Equal(["You say, 'hi'."], _player.Lines());
    }

    // ===== 4. Typing stops a chain =====

    [Fact]
    public async Task ATypedLine_RunsNext_AndThrowsTheRestAway()
    {
        await Type("kick guard;kick guard;kick guard");
        _game.Queue(_player, "flee");

        await WaitOut(KickRounds);
        // Flee rolls its own dice
        Assert.Contains(_player.Lines(), line => line is "You flee head over heels." or "PANIC!  You couldn't escape!");

        await Pulses(10);
        Assert.Empty(_player.Lines());
        Assert.Equal(_guard.MaxHitPoints - 5, _guard.HitPoints);
    }

    [Fact]
    public async Task ASayTypedDuringTheWait_RunsAtOnce_AndDoesntStopTheChain()
    {
        await Type("kick guard;kick guard");

        _game.Queue(_player, "say hi");
        await _game.Pulse();
        Assert.Equal(["You say, 'hi'."], _player.Lines());

        await WaitOut(KickRounds);
        Assert.Equal([Kicked], _player.Lines());
    }

    [Fact]
    public async Task SeveralCommandsTypedDuringTheWait_WaitToo_AndThenTakeTheChainsPlace()
    {
        await Type("kick guard;kick guard");

        _game.Queue(_player, "say hi;say bye");
        await WaitOut(KickRounds);
        Assert.Equal(["You say, 'hi'."], _player.Lines());

        await Pulses(3);
        Assert.Equal(["You say, 'bye'."], _player.Lines());
        await Pulses(10);
        Assert.Empty(_player.Lines());
        Assert.Equal(_guard.MaxHitPoints - 5, _guard.HitPoints);
    }

    // ===== 5. Each part can be an alias =====

    [Fact]
    public async Task EachPart_CanBeAnAlias()
    {
        Player.SetSpell(new SpellId(32), 100);
        await Type("alias mm cast 'magic missile'");

        Assert.Equal(["Your magic missile hits a guard! [24]"], await Type("mm guard;mm guard"));
        while (Player.WaitState > 0)
        {
            Player.DecrementWaitState();
        }

        await Pulses(3);
        Assert.Equal(["Your magic missile hits a guard! [24]"], _player.Lines());
    }

    [Fact]
    public async Task AnAliasLine_IsCutToo_SoTheAliasGetsTheFirstPart_AndTheRestRuns()
    {
        Assert.Equal(["Ok - x = look"], await Type("alias x look;score"));

        await Pulses(3);
        Assert.Contains(_player.Lines(), line => line.StartsWith("You have scored"));
        Assert.Equal(["         x = [look]"], await Type("alias"));
    }

    // ===== 6. Limits =====

    [Fact]
    public async Task ARestOver79Characters_IsDropped_AndTheFirstPartRuns()
    {
        var lines = await Type("north;say " + new string('a', 76));
        Assert.Equal("***Multi-command-line too long or too complex.", lines[0]);
        Assert.Equal(Hall, Player.RoomId);

        await Pulses(10);
        Assert.Empty(_player.Lines());
    }

    [Fact]
    public async Task ARestOf79Characters_Runs()
    {
        var say = "say " + new string('a', 75);
        await Type("north;" + say);

        await Pulses(3);
        Assert.Equal([$"You say, '{new string('a', 75)}'."], _player.Lines());
    }

    [Theory]
    [InlineData("alias x say hi&x")]
    [InlineData("alias x say hi&look& X now")]
    [InlineData("alias x say hi&x%")]
    [InlineData("alias x say hi&%x")]
    [InlineData("alias x say hi&% x")]
    public async Task AnAliasThatCallsItself_IsRefused(string line)
    {
        Assert.Equal(["Recursive aliases are not allowed!"], await Type(line));
        Assert.Equal([Usage], await Type("alias"));
    }

    /// <summary>Its first command is translated only once, so it can't call itself (AliasCommandTests uses "say %").</summary>
    [Theory]
    [InlineData("alias x say hi&xyz", "Ok - x = say hi;xyz")]
    [InlineData("alias x x&look", "Ok - x = x;look")]
    public async Task AnAliasThatDoesntCallItself_IsNotRefused(string line, string reply)
    {
        Assert.Equal([reply], await Type(line));
    }

    // ===== 7. Leaving =====

    [Fact]
    public async Task QuitInAChain_EndsTheSession_AndNothingAfterItRuns()
    {
        await Type("north;quit;south");

        await Pulses(3);
        Assert.Equal(["Goodbye!"], _player.Lines());
        Assert.True(_player.Context.Ended.IsCancellationRequested);

        await Pulses(10);
        Assert.Equal(Hall, Player.RoomId);
    }

    [Fact]
    public async Task APlayerWhoDisconnects_LeavesTheRestOfTheirChainBehind()
    {
        await Type("north;south");

        _player.Context.End();
        await Pulses(10);

        Assert.Equal(Hall, Player.RoomId);
    }

    // ===== What must stay the same =====

    [Fact]
    public async Task ALineWithoutSemicolon_RunsAsToday()
    {
        Assert.Equal(["You say, 'a & b'."], await Type("say a & b"));

        await Pulses(10);
        Assert.Empty(_player.Lines());
    }

    private async Task KicksThenBashes(string line)
    {
        Assert.Equal([Kicked], await Type(line));

        await WaitOut(KickRounds);
        Assert.Equal(Bashed, _player.Lines());
        Assert.Equal(BashRounds, Player.WaitState);
    }

    /// <summary>
    /// A wait of so many rounds runs out with a pulse in each, and nothing runs meanwhile; then the pulse after.
    /// </summary>
    private async Task WaitOut(int rounds)
    {
        for (var round = 0; round < rounds; round++)
        {
            await _game.Pulse();
            Assert.Empty(_player.Lines());
            Player.DecrementWaitState();
        }

        await _game.Pulse();
    }

    private async Task Pulses(int count)
    {
        for (var pulse = 0; pulse < count; pulse++)
        {
            await _game.Pulse();
        }
    }

    private async Task<IReadOnlyList<string>> Type(string line)
    {
        await _game.Type(_player, line);
        return _player.Lines();
    }

    /// <summary>Level 1, so it never saves against a spell (legacy level / 2).</summary>
    private MobInstance Mob(string name, int hitPoints)
    {
        var mob = new MobInstance(++_ids, new MobDefinition(
            100, name, $"a {name}", "Someone is here.", "Desc", 1, "Human", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, hitPoints, 0, new List<MobAttack>(), null));
        _world.Population.Enter(mob, Yard);
        return mob;
    }
}

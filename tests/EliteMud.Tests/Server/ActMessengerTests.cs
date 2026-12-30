using EliteMud.Application.Characters;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Server.Adapters.Commands.Shared;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Combat;

namespace EliteMud.Tests.Server;

/// <summary>
/// Act messages reach the players in the actor's room that each target names, worded for each of them, whether
/// the actor and victim are players or mobs (#79).
/// </summary>
public sealed class ActMessengerTests : IDisposable
{
    private const int Arena = 1;
    private const int Alley = 2;

    private readonly MobInstance _rat;
    private readonly TestConnection _actor;
    private readonly TestConnection _victim;
    private readonly TestConnection _observer;
    private readonly TestConnection _elsewhere;
    private readonly WorldState _world;
    private readonly ConnectionRegistry _connections = new();
    private readonly ActMessenger _act;

    public ActMessengerTests()
    {
        var ratDefinition = new MobDefinition(
            100, "rat", "a rat", "A rat is here.", "Desc", 5, "Animal", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 10, 0, new List<MobAttack>(), null);
        _rat = new MobInstance(1, ratDefinition);
        _world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition>
            {
                [Arena] = new(Arena, "Arena", "Sand.", new List<ExitDefinition>()),
                [Alley] = new(Alley, "Alley", "A narrow alley.", new List<ExitDefinition>())
            }),
            new Dictionary<int, MobDefinition> { [100] = ratDefinition },
            new Dictionary<int, ObjectDefinition>(),
            new Dictionary<int, List<MobInstance>> { [Arena] = new() { _rat }, [Alley] = new() },
            new Dictionary<int, List<ObjectInstance>> { [Arena] = new(), [Alley] = new() },
            new List<ZoneDefinition>());

        _actor = new TestConnection(1, new PlayerState(1, "Actor", Arena, level: 5, "warrior", "human", sex: Sex.Male));
        _victim = new TestConnection(2, new PlayerState(2, "Victim", Arena, level: 5, "warrior", "human", sex: Sex.Female));
        _observer = new TestConnection(3, new PlayerState(3, "Observer", Arena, level: 5, "warrior", "human", sex: Sex.Male));
        _elsewhere = new TestConnection(4, new PlayerState(4, "Elsewhere", Alley, level: 5, "warrior", "human", sex: Sex.Male));

        foreach (var connection in new[] { _actor, _victim, _observer, _elsewhere })
        {
            _connections.Add(connection.Context);
            _world.Population.Enter(connection.Context.Player, connection.Context.Player.RoomId);
        }

        _act = TestActMessenger.For(_world, _connections);
    }

    public void Dispose()
    {
        _actor.Dispose();
        _victim.Dispose();
        _observer.Dispose();
        _elsewhere.Dispose();
    }

    private PlayerState Actor => _actor.Context.Player;
    private PlayerState Victim => _victim.Context.Player;

    [Fact]
    public void ToChar_ReachesOnlyTheActor()
    {
        _act.ToChar(Actor, "$n poke $N.", Victim);

        Assert.Equal(new[] { "You poke Victim." }, _actor.Lines());
        AssertNothingFor(_victim, _observer, _elsewhere);
    }

    [Fact]
    public void ToVict_ReachesOnlyTheVictim()
    {
        _act.ToVict(Actor, "$n pokes $N.", Victim);

        Assert.Equal(new[] { "Actor pokes you." }, _victim.Lines());
        AssertNothingFor(_actor, _observer, _elsewhere);
    }

    [Fact]
    public void ToRoom_ReachesEveryoneInTheActorsRoom_TheActorIncluded()
    {
        _act.ToRoom(Actor, "$n shouts.");

        Assert.Equal(new[] { "You shouts." }, _actor.Lines());
        Assert.Equal(new[] { "Actor shouts." }, _victim.Lines());
        Assert.Equal(new[] { "Actor shouts." }, _observer.Lines());
        Assert.Empty(_elsewhere.Lines());
    }

    [Fact]
    public void RoomIsTold_ReachesTheRoomButNotTheActor()
    {
        _act.RoomIsTold(Actor, "$n pokes $N.", Victim);

        Assert.Equal(new[] { "Actor pokes you." }, _victim.Lines());
        Assert.Equal(new[] { "Actor pokes Victim." }, _observer.Lines());
        AssertNothingFor(_actor, _elsewhere);
    }

    [Fact]
    public void ToNotVict_ReachesTheRoomButNotTheActorOrVictim()
    {
        _act.ToNotVict(Actor, "$n pokes $N.", Victim);

        Assert.Equal(new[] { "Actor pokes Victim." }, _observer.Lines());
        AssertNothingFor(_actor, _victim, _elsewhere);
    }

    [Fact]
    public void RoomIsTold_WithAText_ShowsItAsItIs()
    {
        _act.RoomIsTold(Actor, "$n says $t.", textArg: "$n $t {a^b}");

        Assert.Equal(new[] { "Actor says $n $t {a^b}." }, _victim.Lines());
        Assert.Equal(new[] { "Actor says $n $t {a^b}." }, _observer.Lines());
        AssertNothingFor(_actor, _elsewhere);
    }

    /// <summary>The victim is blind.</summary>
    [Fact]
    public void AnAnswer_ReachesTheActor_AndThoseWhoSeeThem_WithBothThings()
    {
        Blind(Victim);

        _act.Reply(Actor, new Answer("You put $p in $P.", Thing("a sword"), Thing("a bag"), RoomSees: "$n puts $p in $P."));

        Assert.Equal(new[] { "You put a sword in a bag." }, _actor.Lines());
        Assert.Equal(new[] { "Actor puts a sword in a bag." }, _observer.Lines());
        AssertNothingFor(_victim, _elsewhere);

        _act.Reply(Actor, new Answer("$p won't fit in $P, $t.", Thing("a sword"), Thing("a bag"), "$p $P"));

        Assert.Equal(new[] { "A sword won't fit in a bag, $p $P." }, _actor.Lines());
        AssertNothingFor(_victim, _observer, _elsewhere);
    }

    /// <summary>$o is the thing's keywords. The victim is blind.</summary>
    [Fact]
    public void ALineAboutThings_ReadsSomething_ForWhoeverCantSeeThem()
    {
        Blind(Victim);

        _act.RoomIsTold(Actor, "$n puts $p in $P: $o.", Thing("a sword"), Thing("a bag"));

        Assert.Equal(new[] { "Actor puts a sword in a bag: thing." }, _observer.Lines());
        Assert.Equal(new[] { "Someone puts something in something: something." }, _victim.Lines());
    }

    private static ObjectDefinition Thing(string shortDescription) => new(
        1, "thing", shortDescription, "A thing is here.", "Desc", "Other", [], [], null, [], 1, 1, []);

    [Fact]
    public void AreTold_ReachesThemWhereverTheyAre_ButNotTheActor()
    {
        _act.AreTold([Actor, _elsewhere.Context.Player], Actor, "$n shouts.");

        Assert.Equal(new[] { "Actor shouts." }, _elsewhere.Lines());
        AssertNothingFor(_actor, _victim, _observer);
    }

    /// <summary>The victim is blind.</summary>
    [Fact]
    public void WhatTheRoomSees_TheBlindDontRead_AndWhatItIsTold_TheyReadOfSomeone()
    {
        Blind(Victim);

        _act.RoomSees(Actor, "$n rests.");
        Assert.Equal(new[] { "Actor rests." }, _observer.Lines());
        AssertNothingFor(_actor, _victim, _elsewhere);

        _act.RoomIsTold(Actor, "$n sits.");
        Assert.Equal(new[] { "Actor sits." }, _observer.Lines());
        Assert.Equal(new[] { "Someone sits." }, _victim.Lines());
        AssertNothingFor(_actor, _elsewhere);
    }

    /// <summary>
    /// A line that is only seen is about the first it names. The rat isn't seen by anyone, so the lines that begin with it
    /// are left out, whoever acts. One that names nobody is about the actor.
    /// </summary>
    [Theory]
    [InlineData("$N flails at $n.", false)]
    [InlineData("$N flails.", false)]
    [InlineData("$n claws $N.", true)]
    [InlineData("$n grins.", true)]
    [InlineData("Fur flies.", true)]
    public void ALineOnlySeen_IsAboutTheFirstItNames(string line, bool read)
    {
        var act = new ActMessenger(
            new ActMessageService(), _world, new SessionCharacterOutput(_connections),
            new Sight([.. Sight.Standard.InOrder, new NobodySees(_rat)]));

        act.Send(Actor, new SkillMessage(SkillMessageTarget.Others, line, _rat, OnlySeen: true));
        Assert.Equal(read ? 1 : 0, _observer.Lines().Count);

        // Told, everybody reads it
        act.Send(Actor, new SkillMessage(SkillMessageTarget.Others, line, _rat));
        Assert.Single(_observer.Lines());
    }

    private static void Blind(ICombatant who) => who.AddAffect(new Affect
    {
        Source = AffectSource.File(1), Name = "Blindness", DurationHours = 5, InvocationLevel = 10, Flag = Blindness.Flag
    });

    private sealed class NobodySees(ICombatant hidden) : ISightRule
    {
        public bool CanSee(ICombatant viewer, ICombatant other) => other != hidden;

        public bool CanSee(ICombatant viewer, ObjectDefinition thing) => true;
    }

    [Fact]
    public void AMobActor_IsSeenByThePlayersInItsRoom_AndToCharGoesNowhere()
    {
        _act.ToChar(_rat, "You bite $N.", Victim);
        _act.ToVict(_rat, "$n bites you.", Victim);
        _act.ToNotVict(_rat, "$n bites $N.", Victim);

        Assert.Equal(new[] { "A rat bites you." }, _victim.Lines());
        Assert.Equal(new[] { "A rat bites Victim." }, _actor.Lines());
        Assert.Equal(new[] { "A rat bites Victim." }, _observer.Lines());
        Assert.Empty(_elsewhere.Lines());
    }

    [Theory]
    [InlineData("#R$n bites you.#N", "A rat bites you.")]
    [InlineData("#:b#w$n bites you.#N", "A rat bites you.")]
    [InlineData("#x$n bites you.", "#xa rat bites you.")] // no color
    public void ALineThatBeginsWithAColor_HasItsCapitalAfterIt(string message, string seen)
    {
        _act.ToVict(_rat, message, Victim);

        Assert.Equal(new[] { seen }, _victim.Lines());
    }

    [Fact]
    public void AMobVictim_IsNamedToTheRoom_AndToVictGoesNowhere()
    {
        _act.ToVict(Actor, "$n kicks you.", _rat);
        _act.ToNotVict(Actor, "$n kicks $N.", _rat);

        Assert.Equal(new[] { "Actor kicks a rat." }, _victim.Lines());
        Assert.Equal(new[] { "Actor kicks a rat." }, _observer.Lines());
        AssertNothingFor(_actor, _elsewhere);
    }

    /// <summary>Legacy act()'s random choice (comm.c:1535): the die picks the first, second or third.</summary>
    [Theory]
    [InlineData(0, "You wave.")]
    [InlineData(1, "You nod.")]
    [InlineData(2, "You smile.")]
    public void AChoiceInBraces_PicksOne(int roll, string seen)
    {
        TestActMessenger.For(_world, _connections, new FixedRandom(roll)).ToChar(Actor, "You {wave^nod^smile}.");

        Assert.Equal(new[] { seen }, _actor.Lines());
    }

    [Fact]
    public void AChoiceInBraces_IsPickedForEachViewer()
    {
        var act = TestActMessenger.For(_world, _connections, new SequenceRandom(0, 1));

        act.RoomIsTold(Actor, "$n {waves^nods}.");

        Assert.Equal(
            new[] { "Actor nods.", "Actor waves." },
            _victim.Lines().Concat(_observer.Lines()).Order());
    }

    /// <summary>As legacy's "{Sim Sala Bim Bam Bom???^{Olle^Gryffe^Bolle} ...}" (spell_parser.c:892).</summary>
    [Fact]
    public void AChoiceInsideAChoice_IsPickedToo()
    {
        TestActMessenger.For(_world, _connections, new FixedRandom(1)).ToChar(Actor, "You {wave^{nod^smile}}.");

        Assert.Equal(new[] { "You smile." }, _actor.Lines());
    }

    [Fact]
    public void TextWithoutBraces_IsUnchanged()
    {
        TestActMessenger.For(_world, _connections, new FixedRandom(1)).ToNotVict(Actor, "$n pokes $N.", Victim);

        Assert.Equal(new[] { "Actor pokes Victim." }, _observer.Lines());
    }

    /// <summary>
    /// As legacy act() (comm.c:1535-1638): braces without a "^" are one choice, a "^" outside braces cuts off the rest
    /// of the line, a lone "}" is left out, and braces never closed run to the end of the line.
    /// </summary>
    [Theory]
    [InlineData("$n bashes down the {door}.", 0, "Actor bashes down the door.")]
    [InlineData("$n bashes down the wolf^ with ease.", 0, "Actor bashes down the wolf")]
    [InlineData("$n bashes down the wolf} with ease.", 0, "Actor bashes down the wolf with ease.")]
    [InlineData("$n {waves^nods", 0, "Actor waves")]
    [InlineData("$n {waves^nods", 1, "Actor nods")]
    [InlineData("$n {waves^nods} {^}.", 0, "Actor waves .")]
    public void StrayBracesAndCarets_AreReadAsLegacyReadsThem(string message, int roll, string seen)
    {
        TestActMessenger.For(_world, _connections, new FixedRandom(roll)).ToNotVict(Actor, message, Victim);

        Assert.Equal(new[] { seen }, _observer.Lines());
    }

    private static void AssertNothingFor(params TestConnection[] connections)
    {
        foreach (var connection in connections)
        {
            Assert.Empty(connection.Lines());
        }
    }
}

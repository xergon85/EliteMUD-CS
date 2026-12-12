using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;
using Microsoft.Extensions.Logging;

namespace EliteMud.Tests.Spells;

/// <summary>
/// Spells wearing off at the game hour, for every character, players and mobs alike (legacy affect_update,
/// spell_parser.c:43, once a mud hour from comm.c:604). Only the character itself is told (act ... TO_CHAR), so a mob's
/// spell wears off without a word.
/// </summary>
public sealed class AffectTickTests : IDisposable
{
    private const int Yard = 1;
    private const int Pit = 2;

    private readonly List<IDisposable> _disposables = new();
    private readonly WorldState _world;
    private readonly TestGame _game;
    private int _ids;

    public AffectTickTests()
    {
        var rooms = new[]
        {
            new RoomDefinition(Yard, "Yard", "Gravel.", new List<ExitDefinition>()),
            new RoomDefinition(Pit, "Pit", "Blood.", new List<ExitDefinition>())
        };
        _world = new WorldState(
            new WorldDefinition(rooms.ToDictionary(room => room.Id)),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            rooms.ToDictionary(room => room.Id, _ => new List<MobInstance>()),
            rooms.ToDictionary(room => room.Id, _ => new List<ObjectInstance>()),
            new List<ZoneDefinition>());
        _game = new TestGame(_world, new FixedRandom(1)); // casting never fails
        _disposables.Add(_game);
    }

    public void Dispose() => _disposables.ForEach(disposable => disposable.Dispose());

    [Fact]
    public void ASpellOnAMob_WearsOffOnTheThirdTick_WithoutAWord()
    {
        var onlooker = Player("Onlooker");
        var guard = Guard(Yard);
        var stats = new EffectiveStats(RulesContent.Empty);
        var armorClass = stats.Get(guard, AffectLocation.ArmorClass);
        guard.AddAffect(Armor(hours: 2));

        _game.Regenerate();
        _game.Regenerate();
        Assert.Equal(armorClass - 20, stats.Get(guard, AffectLocation.ArmorClass));

        _game.Regenerate();

        Assert.Empty(guard.Affects);
        Assert.Equal(armorClass, stats.Get(guard, AffectLocation.ArmorClass));
        Assert.Empty(onlooker.Lines());
    }

    [Fact]
    public async Task APlayersSpell_LastsATickPastZero_ThenTellsThem()
    {
        var player = Player("Caster");
        player.Context.Player.AddAffect(Armor(hours: 2));

        _game.Regenerate();
        _game.Regenerate();
        await _game.Type(player, "affects");

        Assert.Contains("  Duration: 0 hours", player.Lines());

        _game.Regenerate();

        Assert.Empty(player.Context.Player.Affects);
        Assert.Equal(new[] { "You feel less protected." }, player.Lines());
    }

    [Fact]
    public async Task Bless_WearsOffWhole_OnAMobToo()
    {
        var caster = Caster("bless");
        var guard = Guard(Yard);
        await _game.Type(caster, "cast 'bless'");
        caster.Context.Player.WaitState = 0;
        await _game.Type(caster, "cast 'bless' guard");
        caster.Lines();
        Assert.Equal(2, guard.Affects.Count);
        foreach (var affect in caster.Context.Player.Affects.Concat(guard.Affects))
        {
            affect.DurationHours = 0;
        }

        _game.Regenerate();

        Assert.Empty(caster.Context.Player.Affects);
        Assert.Empty(guard.Affects);
        Assert.Equal(new[] { "You feel less righteous." }, caster.Lines());
    }

    /// <summary>Armor lasts 24 hours, so 25 ticks, as in legacy.</summary>
    [Fact]
    public async Task AMobAndAPlayer_GivenTheSameSpell_LoseItOnTheSameTick()
    {
        var caster = Caster("armor");
        var guard = Guard(Yard);
        await _game.Type(caster, "cast 'armor'");
        caster.Context.Player.WaitState = 0;
        await _game.Type(caster, "cast 'armor' guard");
        caster.Lines();

        for (var tick = 0; tick < 24; tick++)
        {
            _game.Regenerate();
        }

        Assert.Single(caster.Context.Player.Affects);
        Assert.Single(guard.Affects);
        Assert.Empty(caster.Lines());

        _game.Regenerate();

        Assert.Empty(caster.Context.Player.Affects);
        Assert.Empty(guard.Affects);
        Assert.Equal(new[] { "You feel less protected." }, caster.Lines());
    }

    [Fact]
    public void AMob_IsTicked_WithNoPlayerInTheGame()
    {
        var guard = Guard(Pit);
        guard.AddAffect(Armor(hours: 0));

        _game.Regenerate();

        Assert.Empty(guard.Affects);
    }

    [Fact]
    public void AMobThatFails_IsLogged_AndTheOthersAreStillTicked()
    {
        var player = Player("Caster");
        player.Context.Player.AddAffect(Armor(hours: 0));
        var broken = Guard(Pit);
        var guard = Guard(Pit);
        guard.AddAffect(Armor(hours: 0));
        broken.AddAffects([null!]); // its tick throws, before the other guard's

        _game.Regenerate();

        Assert.Empty(guard.Affects);
        Assert.Equal(new[] { "You feel less protected." }, player.Lines());
        var error = Assert.Single(_game.Log.GetSnapshot(), record => record.Level == LogLevel.Error);
        Assert.Equal("[Affects] Error ticking the affects of a guard", error.Message);
        Assert.IsType<NullReferenceException>(error.Exception);
    }

    private static Affect Armor(int hours) => new()
    {
        Type = AffectType.Armor,
        Location = AffectLocation.ArmorClass,
        Modifier = -20,
        DurationHours = hours,
        WearOffMessage = "You feel less protected."
    };

    private TestConnection Caster(string spell)
    {
        var caster = Player("Caster");
        caster.Context.Player.SetSpell(spell == "armor" ? SpellType.Armor : SpellType.Bless, 100);
        return caster;
    }

    private TestConnection Player(string name)
    {
        var connection = _game.Connect(
            new PlayerState(++_ids, name, Yard, level: 10, "cleric", "human", sex: 1)
            {
                MaxHitPoints = 100, HitPoints = 100, Mana = 100, MaxMana = 100
            });
        _disposables.Insert(0, connection);
        return connection;
    }

    private MobInstance Guard(int room)
    {
        var guard = new MobInstance(++_ids, new MobDefinition(
            100, "guard", "a guard", "Someone is here.", "Desc", 1, "Human", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), new List<string>(), 10, 1000, 0, new List<MobAttack>(), null));
        _world.Population.Enter(guard, room);
        return guard;
    }
}

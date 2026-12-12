using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Combat;

/// <summary>
/// Resisting a spell as in legacy: magic resistance stops a damage spell (magic_resist, spell_parser.c:372) and a save
/// halves its damage (saves_spell, spell_parser.c:328). Each resistance is a percent chance, higher is better. Every
/// roll gives the same number here; the guard is level 0, so it resists nothing of its own (legacy level / 2).
/// </summary>
public sealed class ResistanceTests : IDisposable
{
    private const int Yard = 1;
    private const int Pit = 2;

    // Everyone is a magic-user, and understands the magic words
    private const string Heard = "Caster mumbles the formula, 'magic missile'";

    private readonly List<IDisposable> _disposables = new();
    private readonly WorldState _world;
    private int _ids;

    public ResistanceTests()
    {
        var rooms = new[]
        {
            new RoomDefinition(Yard, "Yard", "Gravel.", new List<ExitDefinition>()),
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

    /// <summary>
    /// Magic missile against the magic save, the other two against the physical one (magic.c:125-140). Every die
    /// shows 2: at level 10 magic missile does 28, burning hands 9 and lightning bolt 16; half rounds down.
    /// </summary>
    [Theory]
    [InlineData("magic missile", AffectLocation.SavingMagic, 14)]
    [InlineData("magic missile", AffectLocation.SavingPhysical, 28)]
    [InlineData("burning hands", AffectLocation.SavingPhysical, 4)]
    [InlineData("burning hands", AffectLocation.SavingMagic, 9)]
    [InlineData("lightning bolt", AffectLocation.SavingPhysical, 8)]
    [InlineData("lightning bolt", AffectLocation.SavingMagic, 16)]
    public async Task ASave_HalvesTheDamage(string spell, AffectLocation save, int damage)
    {
        var game = Game(roll: 2);
        var caster = Caster(game, spell);
        var guard = Guard();
        guard.AddAffect(Resistance(save, 100));

        await game.Type(caster, $"cast '{spell}' guard");

        Assert.Equal(new[] { $"Your {spell} hits a guard! [{damage}]" }, caster.Lines());
        Assert.Equal(1000 - damage, guard.HitPoints);
        Assert.Same(guard, caster.Context.Player.Fighting);
    }

    [Fact]
    public async Task MagicResistance_StopsTheSpell_WithoutAFight_ButTheCasterStillPays()
    {
        var game = Game(roll: 1);
        var caster = Caster(game, "magic missile", Pit);
        var rival = Player(game, "Rival", Pit);
        var onlooker = Player(game, "Onlooker", Pit);
        rival.Context.Player.AddAffect(Resistance(AffectLocation.MagicResistance, 100));

        await game.Type(caster, "cast 'magic missile' rival");

        Assert.Equal(new[] { "Your magic fails to affect Rival." }, caster.Lines());
        Assert.Equal(new[] { Heard, "Caster's magic fails to affect you." }, rival.Lines());
        Assert.Equal(new[] { Heard, "Caster's spell fails to affect Rival." }, onlooker.Lines());
        Assert.Equal(100, rival.Context.Player.HitPoints);
        Assert.Null(caster.Context.Player.Fighting);
        Assert.Null(rival.Context.Player.Fighting);
        Assert.Equal(100 - 6, caster.Context.Player.Mana);
        Assert.Equal(1, caster.Context.Player.WaitState);
    }

    /// <summary>
    /// Legacy number(1, 100) &lt; MIN(85, resistance): at 100, rolls of 1 to 84 stop the spell and 85 or more (16 in
    /// 100) get through.
    /// </summary>
    [Theory]
    [InlineData(84, false)]
    [InlineData(85, true)]
    public async Task MagicResistance_CountsAtMost85(int roll, bool getsThrough)
    {
        var game = Game(roll);
        var caster = Caster(game, "magic missile");
        var guard = Guard();
        guard.AddAffect(Resistance(AffectLocation.MagicResistance, 100));

        await game.Type(caster, "cast 'magic missile' guard");

        Assert.Equal(getsThrough, guard.HitPoints < 1000);
        Assert.Equal(getsThrough, guard.Fighting != null);
    }

    /// <summary>
    /// A mob whose R line gives magic resistance 50: a roll of 49 stops magic missile, 50 gets through.
    /// </summary>
    [Theory]
    [InlineData(49, false)]
    [InlineData(50, true)]
    public async Task AMobsOwnMagicResistance_StopsTheSpell(int roll, bool getsThrough)
    {
        var game = Game(roll);
        var caster = Caster(game, "magic missile");
        var guard = Guard(new MobSaves(MagicResistance: 50));

        await game.Type(caster, "cast 'magic missile' guard");

        Assert.Equal(getsThrough, guard.HitPoints < 1000);
        Assert.Equal(!getsThrough, caster.Lines().SequenceEqual(new[] { "Your magic fails to affect a guard." }));
    }

    [Fact]
    public async Task Bless_GivesBothItsBonuses()
    {
        var game = Game();
        var caster = Caster(game, "bless");

        await game.Type(caster, "cast 'bless'");
        caster.Lines();
        await game.Type(caster, "affects");

        Assert.Equal(
            new[] { (AffectLocation.Hitroll, 2, 6), (AffectLocation.SavingMagic, 5, 6) },
            caster.Context.Player.Affects.Select(affect => (affect.Location, affect.Modifier, affect.DurationHours)));
        var shown = string.Join("\n", caster.Lines());
        Assert.Contains("Hit Roll by +2", shown);
        Assert.Contains("Saving Throw vs Magic by +5", shown);
    }

    [Fact]
    public async Task Bless_CastAgain_ReplacesBoth()
    {
        var game = Game();
        var caster = Caster(game, "bless");

        await game.Type(caster, "cast 'bless'");
        caster.Context.Player.WaitState = 0;
        await game.Type(caster, "cast 'bless'");

        Assert.Equal(2, caster.Context.Player.Affects.Count);
    }

    [Fact]
    public async Task Bless_WearsOffWhole()
    {
        var game = Game();
        var caster = Caster(game, "bless");
        await game.Type(caster, "cast 'bless'");
        caster.Lines();
        foreach (var affect in caster.Context.Player.Affects)
        {
            affect.DurationHours = 0; // the last hour
        }

        game.Regenerate();

        Assert.Empty(caster.Context.Player.Affects);
        Assert.Equal(new[] { "You feel less righteous." }, caster.Lines());
    }

    /// <summary>
    /// Bless's +5 makes a save of 5: a roll of 5 halves magic missile (4d6 showing 5 + 20 at level 10 = 40). Today's
    /// saving throw took the bonus off instead.
    /// </summary>
    [Theory]
    [InlineData(false, 40)]
    [InlineData(true, 20)]
    public async Task Bless_HelpsAgainstMagic(bool blessed, int damage)
    {
        var game = Game(roll: 5);
        var caster = Caster(game, "magic missile");
        Know(caster, "bless");
        var guard = Guard();
        if (blessed)
        {
            await game.Type(caster, "cast 'bless' guard");
            caster.Context.Player.WaitState = 0;
            caster.Lines();
        }

        await game.Type(caster, "cast 'magic missile' guard");

        Assert.Equal(new[] { $"Your magic missile hits a guard! [{damage}]" }, caster.Lines());
    }

    [Theory]
    [InlineData("armor")]
    [InlineData("bless")]
    [InlineData("cure light")]
    [InlineData("cure critic")]
    public async Task HelpfulSpells_CannotBeResisted(string spell)
    {
        var game = Game(roll: 1);
        var caster = Caster(game, spell);
        var friend = Player(game, "Friend");
        friend.Context.Player.HitPoints = 50;
        friend.Context.Player.AddAffect(Resistance(AffectLocation.MagicResistance, 100));

        await game.Type(caster, $"cast '{spell}' friend");

        Assert.DoesNotContain(caster.Lines(), line => line.Contains("fails to affect"));
        Assert.True(friend.Context.Player.HitPoints > 50 || friend.Context.Player.Affects.Count > 1);
    }

    /// <summary>An affect of its own type, so it doesn't replace another.</summary>
    private static Affect Resistance(AffectLocation location, int modifier) => new()
    {
        Type = AffectType.DetectMagic,
        Location = location,
        Modifier = modifier,
        DurationHours = 10
    };

    private TestGame Game(int roll = 1)
    {
        var game = new TestGame(_world, new FixedRandom(roll));
        _disposables.Add(game);
        return game;
    }

    private TestConnection Caster(TestGame game, string spell, int room = Yard)
    {
        var caster = Player(game, "Caster", room);
        Know(caster, spell);
        return caster;
    }

    private static void Know(TestConnection caster, string spell) =>
        caster.Context.Player.SetSpell(
            Enum.GetValues<SpellType>().Single(type => SpellName(type) == spell), 100);

    private static string SpellName(SpellType type) => type switch
    {
        SpellType.MagicMissile => "magic missile",
        SpellType.BurningHands => "burning hands",
        SpellType.LightningBolt => "lightning bolt",
        SpellType.Armor => "armor",
        SpellType.Bless => "bless",
        SpellType.CureLightWounds => "cure light",
        SpellType.CureCritic => "cure critic",
        _ => type.ToString()
    };

    private TestConnection Player(TestGame game, string name, int room = Yard)
    {
        var connection = game.Connect(
            new PlayerState(++_ids, name, room, level: 10, "magic-user", "human", sex: 1)
            {
                MaxHitPoints = 100, HitPoints = 100, Mana = 100, MaxMana = 100
            });
        _disposables.Insert(0, connection);
        return connection;
    }

    private MobInstance Guard(MobSaves? saves = null)
    {
        var guard = new MobInstance(++_ids, new MobDefinition(
            100, "guard", "a guard", "Someone is here.", "Desc", 0, "Human", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 1000, 0, new List<MobAttack>(), null, Saves: saves));
        _world.Population.Enter(guard, Yard);
        return guard;
    }
}

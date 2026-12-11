using EliteMud.Application.Commands;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Commands;

/// <summary>
/// What a player and the room see when someone types "cast" (legacy do_cast, spell_parser.c:656). Magic missile always
/// hits, for 1 + level/2 (6 at level 10). What a hit leads to, such as a death, is in
/// <see cref="EliteMud.Tests.Combat.CastDamageTests"/>.
/// </summary>
public sealed class CastCommandTests : IDisposable
{
    private const int Yard = 1;
    private const int Temple = 2;
    private const int Pit = 3;

    private const string Lawful = "No.  You can't bring yourself to hurt someone here, in this place.";

    private readonly List<IDisposable> _disposables = new();
    private readonly WorldState _world;
    private int _ids;

    public CastCommandTests()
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
    [InlineData("cast 'magic missile' guard")]
    [InlineData("c 'Magic Missile' guard")]
    [InlineData("ca mm guard")]
    [InlineData("cast 1 guard")]
    public async Task Cast_ADamageSpell_HurtsTheGuard_AndStartsTheFight(string line)
    {
        var game = Game();
        var caster = Caster(game);
        var onlooker = Player(game, "Onlooker");
        var guard = Mob("guard");

        await game.Type(caster, line);

        Assert.Equal(new[] { "Your magic missile hits a guard! [6]" }, caster.Lines());
        Assert.Equal(new[] { "Caster casts magic missile at a guard! [6]" }, onlooker.Lines());
        Assert.Equal(guard.MaxHitPoints - 6, guard.HitPoints);
        Assert.Same(guard, caster.Context.Player.Fighting);
        Assert.Same(caster.Context.Player, guard.Fighting);
        AssertPaidFor(caster, SpellType.MagicMissile);
    }

    [Fact]
    public async Task Cast_ADamageSpell_AtNobody_HitsTheOpponent()
    {
        var game = Game();
        var caster = Caster(game);
        var guard = Mob("guard");
        var orc = Mob("orc");
        Fight(caster, guard);

        await game.Type(caster, "cast 'magic missile'");

        Assert.Equal(new[] { "Your magic missile hits a guard! [6]" }, caster.Lines());
        Assert.Null(orc.Fighting);
    }

    [Fact]
    public async Task Cast_ADamageSpell_AtNobody_OutsideAFight_AsksWhom()
    {
        var game = Game();
        var caster = Caster(game);
        Mob("guard");

        await game.Type(caster, "cast 'magic missile'");

        Assert.Equal(new[] { "Cast this spell on whom?" }, caster.Lines());
        AssertNothingSpent(caster);
    }

    /// <summary>A typo doesn't hit the opponent instead, as it does for kick.</summary>
    [Fact]
    public async Task Cast_AtSomeoneWhoIsNotHere_LeavesTheOpponentAlone()
    {
        var game = Game();
        var caster = Caster(game);
        var guard = Mob("guard");
        Fight(caster, guard);

        await game.Type(caster, "cast 'magic missile' nobody");

        Assert.Equal(new[] { "You don't see 'nobody' here." }, caster.Lines());
        Assert.Equal(guard.MaxHitPoints, guard.HitPoints);
        AssertNothingSpent(caster);
    }

    [Theory]
    [InlineData(Temple, "guard", Lawful)]
    [InlineData(Yard, "rival", "Player killing is not allowed.")]
    [InlineData(Yard, "caster", "Aren't we funny today...")]
    [InlineData(Pit, "caster", "Aren't we funny today...")]
    public async Task Cast_ADamageSpell_AgainstTheRules_IsRefused_AndCostsNothing(int room, string victim, string why)
    {
        var game = Game();
        var caster = Caster(game, room);
        caster.Context.Player.SetSpell(SpellType.MagicMissile, 1); // would almost surely improve
        var rival = Player(game, "Rival", room);
        var guard = Mob("guard", room);

        await game.Type(caster, $"cast 'magic missile' {victim}");

        Assert.Equal(new[] { why }, caster.Lines());
        Assert.Empty(rival.Lines());
        foreach (var character in new ICombatant[] { caster.Context.Player, rival.Context.Player, guard })
        {
            Assert.Equal(character.MaxHitPoints, character.HitPoints);
            Assert.Null(character.Fighting);
        }

        AssertNothingSpent(caster);
        Assert.Equal(1, caster.Context.Player.GetSpell(SpellType.MagicMissile));
    }

    [Fact]
    public async Task Cast_AtAnOpponentWhoHasLeft_IsRefused()
    {
        var game = Game();
        var caster = Caster(game, Pit);
        var rival = Player(game, "Rival", Pit);
        caster.Context.Player.Fighting = rival.Context.Player;
        _world.Population.Move(rival.Context.Player, Yard);

        await game.Type(caster, "cast 'magic missile'");

        Assert.Equal(new[] { "They aren't here." }, caster.Lines());
        Assert.Equal(100, rival.Context.Player.HitPoints);
        AssertNothingSpent(caster);
    }

    [Fact]
    public async Task Cast_AHarmfulSpellThatOnlyGivesAnAffect_LandsWithoutAFight()
    {
        var game = Game(Curse());
        var caster = Caster(game);
        var onlooker = Player(game, "Onlooker");
        var guard = Mob("guard");

        await game.Type(caster, "cast curse guard");

        Assert.Equal(new[] { "You cast curse on a guard." }, caster.Lines());
        Assert.Equal(AffectLocation.ArmorClass, Assert.Single(guard.Affects).Location);
        Assert.Null(caster.Context.Player.Fighting);
        Assert.Null(guard.Fighting);
        Assert.Equal(guard.MaxHitPoints, guard.HitPoints);
        AssertPaidFor(caster, SpellType.Armor);
    }

    [Fact]
    public async Task Cast_AHarmfulSpellThatOnlyGivesAnAffect_InALawfulRoom_IsRefused()
    {
        var game = Game(Curse());
        var caster = Caster(game, Temple);
        var guard = Mob("guard", Temple);

        await game.Type(caster, "cast curse guard");

        Assert.Equal(new[] { Lawful }, caster.Lines());
        Assert.Empty(guard.Affects);
        AssertNothingSpent(caster);
    }

    /// <summary>Cure light heals 1d8 + level/2: 6 with these dice.</summary>
    [Theory]
    [InlineData("cast 'cure light wounds'", Yard)]
    [InlineData("cast clw caster", Temple)]
    public async Task Cast_AHealingSpell_OnYourself_Heals(string line, int room)
    {
        var game = Game();
        var caster = Caster(game, room);
        var onlooker = Player(game, "Onlooker", room);
        caster.Context.Player.HitPoints = 50;

        await game.Type(caster, line);

        Assert.Equal(new[] { "You cast cure light wounds and heal yourself for 6 hit points." }, caster.Lines());
        Assert.Equal(new[] { "Caster casts cure light wounds on himself." }, onlooker.Lines());
        Assert.Equal(56, caster.Context.Player.HitPoints);
        AssertPaidFor(caster, SpellType.CureLightWounds);
    }

    [Theory]
    [InlineData(Yard, 50, 6)]
    [InlineData(Temple, 97, 3)]
    public async Task Cast_AHealingSpell_OnAPlayer_HealsThem_UpToTheirMaximum(int room, int hitPoints, int healed)
    {
        var game = Game();
        var caster = Caster(game, room);
        var rival = Player(game, "Rival", room);
        var onlooker = Player(game, "Onlooker", room);
        rival.Context.Player.HitPoints = (short)hitPoints;

        await game.Type(caster, "cast 'cure light wounds' rival");

        Assert.Equal(
            new[] { $"You cast cure light wounds on Rival, healing them for {healed} hit points." }, caster.Lines());
        Assert.Equal(
            new[] { $"Caster casts cure light wounds on you, healing you for {healed} hit points." }, rival.Lines());
        Assert.Equal(new[] { "Caster casts cure light wounds on Rival." }, onlooker.Lines());
        Assert.Equal(hitPoints + healed, rival.Context.Player.HitPoints);
        Assert.Null(caster.Context.Player.Fighting);
    }

    [Theory]
    [InlineData(100, 50, 6)]
    [InlineData(100, 97, 3)]
    [InlineData(50_000, short.MaxValue, 0)] // more than hit points can count to
    public async Task Cast_AHealingSpell_OnAMob_HealsIt_UpToItsMaximum(int maximum, int hitPoints, int healed)
    {
        var game = Game();
        var caster = Caster(game, Temple);
        var onlooker = Player(game, "Onlooker", Temple);
        var guard = Mob("guard", Temple, maximum);
        guard.HitPoints = (short)hitPoints;

        await game.Type(caster, "cast 'cure light wounds' guard");

        Assert.Equal(
            new[] { $"You cast cure light wounds on a guard, healing them for {healed} hit points." }, caster.Lines());
        Assert.Equal(new[] { "Caster casts cure light wounds on a guard." }, onlooker.Lines());
        Assert.Equal(hitPoints + healed, guard.HitPoints);
        AssertPaidFor(caster, SpellType.CureLightWounds);
    }

    [Theory]
    [InlineData(Yard)]
    [InlineData(Temple)]
    public async Task Cast_AProtectiveSpell_OnYourself_AndOnAnother(int room)
    {
        var game = Game();
        var caster = Caster(game, room);
        var rival = Player(game, "Rival", room);
        var onlooker = Player(game, "Onlooker", room);

        await game.Type(caster, "cast armor");
        Assert.Equal(new[] { "You feel someone protecting you." }, caster.Lines());
        AssertPaidFor(caster, SpellType.Armor);

        caster.Context.Player.WaitState = 0;
        await game.Type(caster, "cast armor rival");
        Assert.Equal(new[] { "You cast armor on Rival." }, caster.Lines());
        Assert.Equal(new[] { "You feel someone protecting you." }, rival.Lines());

        Assert.Empty(onlooker.Lines());
        Assert.Equal(AffectType.Armor, Assert.Single(caster.Context.Player.Affects).Type);
        Assert.Equal(AffectType.Armor, Assert.Single(rival.Context.Player.Affects).Type);
    }

    [Theory]
    [InlineData("guard", "a young guard")] // the last to arrive comes first
    [InlineData("2.guard", "a guard")]
    [InlineData("riv", "Rival")]
    public async Task Cast_FindsAWholeWordOfAMobsName_OrTheStartOfAPlayers(string typed, string found)
    {
        var game = Game();
        var caster = Caster(game, Pit);
        Player(game, "Rival", Pit);
        Mob("guard", Pit);
        Mob("young guard", Pit);

        await game.Type(caster, $"cast 'magic missile' {typed}");

        Assert.Equal(new[] { $"Your magic missile hits {found}! [6]" }, caster.Lines());
    }

    [Fact]
    public async Task Cast_AtPartOfAMobsName_FindsNobody()
    {
        var game = Game();
        var caster = Caster(game);
        Mob("guard");

        await game.Type(caster, "cast 'magic missile' gua");

        Assert.Equal(new[] { "You don't see 'gua' here." }, caster.Lines());
    }

    /// <summary>Nothing makes a mob cast yet, but the magic works for any character.</summary>
    [Fact]
    public void Cast_ByAMob_HurtsThePlayer()
    {
        var game = Game();
        var rival = Player(game, "Rival");
        var guard = Mob("guard");

        game.Run<CastCommand>(guard, "'magic missile' rival");

        Assert.Equal(new[] { "A guard casts magic missile at you! [3]" }, rival.Lines());
        Assert.Same(guard, rival.Context.Player.Fighting);
    }

    [Fact]
    public async Task Cast_AndFailing_CostsTheSame_AndStartsNoFight()
    {
        var spells = Spells();
        spells[(int)SpellType.MagicMissile] = spells[(int)SpellType.MagicMissile] with
        {
            Mechanics = new SpellMechanics { DamageFormula = "return 6", SuccessFormula = "return false" }
        };
        var game = Game(spells);
        var caster = Caster(game, Pit);
        var rival = Player(game, "Rival", Pit);

        await game.Type(caster, "cast 'magic missile' rival");

        Assert.Equal(new[] { "You try to cast magic missile, but fail!" }, caster.Lines());
        Assert.Equal(new[] { "Caster tries to cast a spell, but fails!" }, rival.Lines());
        Assert.Null(rival.Context.Player.Fighting);
        AssertPaidFor(caster, SpellType.MagicMissile);
    }

    [Fact]
    public async Task Cast_Improves_WithPractice()
    {
        var game = Game();
        var caster = Caster(game);
        var player = caster.Context.Player;
        player.SetSpell(SpellType.CureLightWounds, 1);

        // A 98% chance each time
        for (var attempt = 0; attempt < 20 && player.GetSpell(SpellType.CureLightWounds) == 1; attempt++)
        {
            player.Mana = player.MaxMana;
            player.WaitState = 0;
            await game.Type(caster, "cast 'cure light wounds'");
        }

        Assert.Equal(2, player.GetSpell(SpellType.CureLightWounds));
        Assert.Equal("Your proficiency in cure light wounds has improved!", caster.Lines()[^1]);
    }

    [Theory]
    [InlineData("cast", "Cast which spell? (usage: cast 'spell name' or cast #id)")]
    [InlineData("cast 'magic missile", "Cast which spell? (usage: cast 'spell name' or cast #id)")]
    [InlineData("cast 'sim sala bim' guard", "You don't know a spell called 'sim sala bim'.")]
    [InlineData("cast bless", "You don't know that spell!")]
    public async Task Cast_WithoutASpellYouKnow_SaysSo(string line, string why)
    {
        var game = Game();
        var caster = Caster(game);
        Mob("guard");

        await game.Type(caster, line);

        Assert.Equal(new[] { why }, caster.Lines());
        AssertNothingSpent(caster);
    }

    /// <summary>The armor spell, made harmful by its data: it only gives an affect.</summary>
    private static Dictionary<int, SpellMetadata> Curse()
    {
        var spells = Spells();
        spells[(int)SpellType.Armor] = spells[(int)SpellType.Armor] with
        {
            Name = "curse", TargetType = nameof(SpellTargetType.SingleEnemy)
        };
        return spells;
    }

    private static Dictionary<int, SpellMetadata> Spells() =>
        ContentLoader.LoadSpells(Path.Combine(RealWorld.RepositoryRoot, "content")).ToDictionary();

    private static void AssertPaidFor(TestConnection caster, SpellType spell)
    {
        var metadata = Spells()[(int)spell];
        Assert.Equal(caster.Context.Player.MaxMana - metadata.ManaCost, caster.Context.Player.Mana);
        Assert.Equal(metadata.WaitStateRounds, caster.Context.Player.WaitState);
    }

    private static void AssertNothingSpent(TestConnection caster)
    {
        Assert.Equal(caster.Context.Player.MaxMana, caster.Context.Player.Mana);
        Assert.Equal(0, caster.Context.Player.WaitState);
    }

    private TestGame Game(IReadOnlyDictionary<int, SpellMetadata>? spells = null)
    {
        var game = new TestGame(_world, new FixedRandom(1), spells: spells);
        _disposables.Add(game);
        return game;
    }

    /// <summary>Knows three spells so well that they can't improve.</summary>
    private TestConnection Caster(TestGame game, int room = Yard)
    {
        var caster = Player(game, "Caster", room);
        foreach (var spell in new[] { SpellType.MagicMissile, SpellType.CureLightWounds, SpellType.Armor })
        {
            caster.Context.Player.SetSpell(spell, 100);
        }

        return caster;
    }

    private TestConnection Player(TestGame game, string name, int room = Yard)
    {
        var connection = game.Connect(
            new PlayerState(++_ids, name, room, level: 10, "magic-user", "human", sex: 1)
            {
                MaxHitPoints = 100, HitPoints = 100
            });
        _disposables.Insert(0, connection);
        return connection;
    }

    private MobInstance Mob(string name, int room = Yard, int hitPoints = 100)
    {
        var mob = new MobInstance(++_ids, new MobDefinition(
            100, name, name == "orc" ? "an orc" : $"a {name}", "Someone is here.", "Desc", 5, "Human", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), new List<string>(), 10, hitPoints, 0, new List<MobAttack>(), null));
        _world.Population.Enter(mob, room);
        return mob;
    }

    private static void Fight(TestConnection player, MobInstance mob)
    {
        player.Context.Player.Fighting = mob;
        player.Context.Player.Position = Position.Fighting;
        mob.Fighting = player.Context.Player;
    }
}

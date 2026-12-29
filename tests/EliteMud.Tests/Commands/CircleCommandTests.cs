using EliteMud.Application.Combat;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;
using EliteMud.Tests.Skills;
using EliteMud.Tests.Spells;

namespace EliteMud.Tests.Commands;

/// <summary>
/// What a player and the room see when someone types "circle" (docs/intents/68-circle-uses-backstab.md; legacy do_circle,
/// act.offensive.c:262): the way around, and then a whole backstab. Both rolls of a skill are from 1 to 101, circle's
/// first.
/// </summary>
public sealed class CircleCommandTests : IDisposable
{
    private const int Yard = 1;
    private const int Temple = 2;
    private const int Pit = 3;

    private const string Around = "You easily circle around an orc.";
    private const string NotAround = "You try to circle around an orc but fail.";
    private const string Stabbed = "An orc makes a strange sound as you place a blade in its back!";
    private const string Avoided = "An orc quickly avoids your backstab and you nearly cut your own finger!";

    private static readonly SkillId Circle = new(372);
    private static readonly SkillId Backstab = new(315);

    // 5 from the weapon and 1 from strength, times 2 at level 10
    private const int Damage = 12;

    private readonly List<IDisposable> _disposables = [];
    private readonly ScriptedDice _dice = new();
    private readonly WorldState _world;
    private int _ids;

    public CircleCommandTests()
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

    // ===== The three rolls =====

    [Fact]
    public async Task InAFight_ItGetsAround_AndBackstabsWhoeverHeFights()
    {
        var game = Game();
        var thor = Thor(game);
        var onlooker = Player(game, "Onlooker");
        var orc = Orc();
        Fight(thor.Context.Player, orc);

        await game.Type(thor, "circle");

        Assert.Equal([Around, $"{Stabbed} [{Damage}]"], thor.Lines());
        Assert.Equal(
            [
                "Thor easily circles around an orc.",
                "Thor places a blade in the back of an orc, resulting in some strange noises and some blood!"
            ],
            onlooker.Lines());
        Assert.Equal((100 - Damage, 2), (orc.HitPoints, thor.Context.Player.WaitState));
        Assert.Equal((2, 1), (_dice.Rolls(1, 101), _dice.Rolls(1, 20)));
    }

    [Fact]
    public async Task APlayer_ReadsOnlyTheStab()
    {
        var game = Game();
        var thor = Thor(game, Pit);
        var rival = Player(game, "Rival", Pit);
        Fight(thor.Context.Player, rival.Context.Player);

        await game.Type(thor, "circle");

        Assert.Equal([$"Suddenly, Thor stabs you in the back! [{Damage}]"], rival.Lines());
        Assert.Equal(100 - Damage, rival.Context.Player.HitPoints);
    }

    [Fact]
    public async Task WhoeverDoesntGetAround_OnlyWaits_AndNothingElseIsRolled()
    {
        var game = Game();
        var thor = Thor(game, Pit);
        var rival = Player(game, "Rival", Pit);
        var onlooker = Player(game, "Onlooker", Pit);
        Fight(thor.Context.Player, rival.Context.Player);
        _dice.Then(1, 101, 101);

        await game.Type(thor, "circle");

        Assert.Equal(["You try to circle around Rival but fail."], thor.Lines());
        Assert.Equal(["Thor tries to circle around you but fails."], rival.Lines());
        Assert.Equal(["Thor tries to circle around Rival but fails."], onlooker.Lines());
        Assert.Equal((100, 2), (rival.Context.Player.HitPoints, thor.Context.Player.WaitState));
        Assert.Equal((1, 0), (_dice.Rolls(1, 101), _dice.Rolls(1, 20)));
    }

    /// <summary>Backstab's own roll, or the armor, which isn't asked about after a roll that failed.</summary>
    [Theory]
    [InlineData(101, 20, 0)]
    [InlineData(1, 1, 1)]
    public async Task WhoeverGetsAround_CanStillMissTheStab(int roll, int armorRoll, int armorRolls)
    {
        var game = Game();
        var thor = Thor(game);
        var orc = Orc();
        Fight(thor.Context.Player, orc);
        _dice.Then(1, 101, 1, roll).Then(1, 20, armorRoll);

        await game.Type(thor, "circle");

        Assert.Equal([Around, Avoided], thor.Lines());
        Assert.Equal((100, 2), (orc.HitPoints, thor.Context.Player.WaitState));
        Assert.Equal((2, armorRolls), (_dice.Rolls(1, 101), _dice.Rolls(1, 20)));
    }

    // ===== Outside a fight =====

    /// <summary>The fight starts with the stab, hit or miss, and not by failing to get around.</summary>
    [Theory]
    [InlineData(101, 1, false)]
    [InlineData(1, 101, true)]
    [InlineData(1, 1, true)]
    public async Task AnIdleOrc_IsInAFight_OnlyOnceHeGetsAround(int circleRoll, int backstabRoll, bool fight)
    {
        var attacks = new Attacks();
        var game = Game(attacks);
        var thor = Thor(game);
        var orc = Orc();
        _dice.Then(1, 101, circleRoll, backstabRoll);

        await game.Type(thor, "circle orc");

        Assert.Equal(fight ? Around : NotAround, thor.Lines()[0]);
        Assert.Equal(fight ? orc : null, thor.Context.Player.Fighting);
        Assert.Equal(fight ? thor.Context.Player : null, orc.Fighting);
        Assert.Equal(2, thor.Context.Player.WaitState);
        Assert.Equal(fight ? 1 : 0, attacks.Count);
    }

    // ===== Whom =====

    [Fact]
    public async Task WhoeverIsNamed_ComesBeforeWhoeverHeFights()
    {
        var game = Game();
        var thor = Thor(game);
        var orc = Orc();
        var troll = Orc("troll");
        Fight(thor.Context.Player, troll);

        await game.Type(thor, "circle orc");

        Assert.Equal((100 - Damage, 100), (orc.HitPoints, troll.HitPoints));
    }

    /// <summary>What backstab itself requires isn't asked.</summary>
    [Fact]
    public async Task SomeoneWhoFightsAnother_CanBeCircled_ThoughNotBackstabbed()
    {
        var game = Game();
        var thor = Thor(game);
        var runa = Player(game, "Runa");
        var orc = Orc();
        Fight(runa.Context.Player, orc);

        await game.Type(thor, "backstab orc");
        Assert.Equal(["You can't backstab a fighting person, too alert!"], thor.Lines());

        await game.Type(thor, "circle orc");
        Assert.Equal([Around, $"{Stabbed} [{Damage}]"], thor.Lines());
        Assert.Same(runa.Context.Player, orc.Fighting);
    }

    // ===== Someone asleep =====

    [Fact]
    public async Task ASleepingMob_IsAlwaysHit_AndHarder()
    {
        var game = Game();
        var thor = Thor(game);
        var orc = Orc();
        orc.Position = Position.Sleeping;
        _dice.Then(1, 101, 101, 101).Then(1, 20, 1);

        await game.Type(thor, "circle orc");

        Assert.Equal([Around, $"{Stabbed} [{Damage * 2}]"], thor.Lines());
    }

    /// <summary>Getting around puts a player on their feet, and the stab was worked out before that.</summary>
    [Fact]
    public async Task ASleepingPlayer_IsAlwaysHit_AndHarder()
    {
        var game = Game();
        var thor = Thor(game, Pit);
        var rival = Player(game, "Rival", Pit).Context.Player;
        rival.Position = Position.Sleeping;
        _dice.Then(1, 101, 101, 101).Then(1, 20, 1);

        await game.Type(thor, "circle rival");

        Assert.Equal((100 - Damage * 2, Position.Fighting), (rival.HitPoints, rival.Position));
    }

    // ===== Two skills =====

    [Theory]
    [InlineData(Position.Standing, Avoided)]
    [InlineData(Position.Sleeping, "An orc makes a strange sound as you place a blade in its back! [24]")]
    public async Task WithoutBackstab_HeGetsAround_AndMissesWhoeverIsAwake(Position position, string read)
    {
        var game = Game();
        var thor = Thor(game);
        thor.Context.Player.SetSkill(Backstab, 0);
        Orc().Position = position;

        await game.Type(thor, "circle orc");

        Assert.Equal([Around, read], thor.Lines());
    }

    /// <summary>
    /// Each by its own roll. Whether it happens has dice of its own, which teach someone with a skill of 1 in 98 of 100
    /// tries, so 20 tries are enough for both.
    /// </summary>
    [Theory]
    [InlineData(new[] { 1, 1 }, 2, 2)]
    [InlineData(new[] { 1, 101 }, 2, 1)]
    [InlineData(new[] { 101 }, 1, 1)]
    public async Task EachSkill_GetsBetterByItsOwnRoll(int[] rolls, int circle, int backstab)
    {
        var game = Game();
        var thor = Thor(game);
        var player = thor.Context.Player;
        player.SetSkill(Circle, 1);
        player.SetSkill(Backstab, 1);
        var orc = Orc();

        for (var tries = 0; tries < 20; tries++)
        {
            _dice.Then(1, 101, rolls);
            if (rolls is [1, 1])
            {
                _dice.Then(1, 20, 1); // the armor stops it, so that the orc lives
            }

            (player.Fighting, player.Position, player.WaitState) = (null, Position.Standing, 0);
            orc.Fighting = null;
            await game.Type(thor, "circle orc");
        }

        Assert.Equal((circle, backstab), (player.GetSkill(Circle), player.GetSkill(Backstab)));
        var read = thor.Lines();
        Assert.Equal(circle - 1, read.Count(line => line == "Your skill - circle around - just improved!"));
        Assert.Equal(backstab - 1, read.Count(line => line == "Your skill - backstab - just improved!"));
    }

    // ===== A kill =====

    [Fact]
    public async Task AStabThatKills_ReadsAsAKill_AfterTheWayAround()
    {
        var game = Game();
        var thor = Thor(game);
        var orc = Orc();
        orc.HitPoints = 1;
        Fight(thor.Context.Player, orc);

        await game.Type(thor, "circle");

        var read = thor.Lines();
        Assert.Equal(
            [
                Around,
                $"An orc makes a strange sound, but it is suddenly very silent as you place a blade in its back. [{Damage}]",
                "An orc is dead!  R.I.P."
            ],
            read.Take(3));
        Assert.Contains("Your blood freezes as you hear an orc's death cry.", read);
        Assert.DoesNotContain(orc, _world.Population.MobsIn(Yard));
        Assert.Equal(2, thor.Context.Player.WaitState);
    }

    // ===== Refused =====

    /// <summary>In this order: each has everything wrong that comes after it.</summary>
    [Theory]
    [InlineData("circle nobody", Position.Sitting, 0, null, "Maybe you should get on your feet first?")]
    [InlineData("circle nobody", Position.Standing, 0, null, "You are too exhausted.")]
    [InlineData("circle nobody", Position.Standing, 100, null, "Circle around whom?")]
    [InlineData("circle", Position.Standing, 100, null, "Circle around whom?")]
    [InlineData("circle thor", Position.Standing, 100, null, "You circle around yourself easily, looking like a fool.")]
    [InlineData("circle orc", Position.Standing, 100, null, "You have to wield a piercing weapon.")]
    [InlineData("circle orc", Position.Standing, 100, "slash", "You have to wield a piercing weapon.")]
    [InlineData("circle orc", Position.Standing, 100, "stab",
        "No.  You can't bring yourself to hurt someone here, in this place.")]
    public async Task WhatIsInTheWay_IsToldInOrder_AndCostsNothing(
        string line, Position position, int movement, string? weapon, string answer)
    {
        var game = Game();
        var thor = Thor(game, Temple, weapon);
        var player = thor.Context.Player;
        player.Position = position;
        player.Movement = (short)movement;
        var orc = Orc(room: Temple);

        await game.Type(thor, line);

        Assert.Equal([answer], thor.Lines());
        Assert.Equal((100, 0), (orc.HitPoints, player.WaitState));
        Assert.Null(orc.Fighting);
        Assert.Null(player.Fighting);
        Assert.Equal(0, _dice.Rolls(1, 101));
    }

    /// <summary>Which backstab itself refuses.</summary>
    [Fact]
    public async Task AStabbingWeaponForBothHands_WillDo()
    {
        var game = Game();
        var thor = Thor(game, slot: EquipmentSlot.BothHands);
        var orc = Orc();

        await game.Type(thor, "circle orc");

        Assert.Equal(100 - Damage, orc.HitPoints);
    }

    // ===== A formula that fails =====

    /// <summary>The swing of a heavy blade takes 10 movement, unless backstab's formula fails: then nothing has happened.</summary>
    [Theory]
    [InlineData("return 1", 90, 2)]
    [InlineData("if level > 5 then return 1/0 end return 1", 100, 0)]
    public async Task WhenBackstabsFormulaFails_NothingIsDoneToldOrPaid(string times, int movement, int wait)
    {
        var skills = SkillTree.Shipped();
        skills.Skill(315)["onHit"]![0]!["times"] = times;
        var content = new SkillContent();
        _disposables.Add(content);
        var game = Game(content: content.Folder(skills, zones: false));
        var thor = Thor(game, weight: 80);
        var player = thor.Context.Player;
        player.Movement = 100;
        var orc = Orc();

        await game.Type(thor, "circle orc");

        var fails = wait == 0;
        Assert.Equal((movement, wait), (player.Movement, player.WaitState));
        Assert.Equal(fails, orc.HitPoints == 100);
        Assert.Equal(fails, orc.Fighting is null);
        Assert.Equal(fails ? InputPulse.BrokenFormula : Around, thor.Lines()[0]);
    }

    // ===== Helpers =====

    /// <summary>Counts every attack, misses included.</summary>
    private sealed class Attacks : ICombatListener
    {
        public int Count { get; private set; }

        public void Hurt(ICombatant attacker, ICombatant victim) => Count++;
    }

    private TestGame Game(ICombatListener? listener = null, string? content = null)
    {
        var game = new TestGame(_world, _dice, listener: listener, content: content);
        _disposables.Add(game);
        return game;
    }

    private static void Fight(ICombatant one, ICombatant other)
    {
        (one.Fighting, one.Position) = (other, Position.Fighting);
        (other.Fighting, other.Position) = (one, Position.Fighting);
    }

    /// <summary>With both skills, as good as they get, and a blade.</summary>
    private TestConnection Thor(
        TestGame game, int room = Yard, string? weapon = "stab", EquipmentSlot slot = EquipmentSlot.Wield, int weight = 1)
    {
        var thor = Player(game, "Thor", room);
        thor.Context.Player.SetSkill(Circle, 100);
        thor.Context.Player.SetSkill(Backstab, 100);
        if (weapon is { } damageType)
        {
            thor.Context.Player.Equip(new ObjectInstance(1, new ObjectDefinition(
                1, "blade", "a blade", "A blade is here.", "Desc", "Weapon",
                new List<string> { "Take", "Wield" }, new List<string>(),
                new ObjectDetails { Weapon = new ObjectWeapon(5, 1, DamageType.Find(damageType)!, 10) },
                new List<int>(), weight, 10, new List<IStatModifier>())), slot);
        }

        return thor;
    }

    private TestConnection Player(TestGame game, string name, int room = Yard)
    {
        var connection = game.Connect(new PlayerState(++_ids, name, room, level: 10, "warrior", "human", sex: Sex.Male)
        {
            MaxHitPoints = 100, HitPoints = 100
        });
        _disposables.Insert(0, connection);
        return connection;
    }

    private MobInstance Orc(string name = "orc", int room = Yard)
    {
        var mob = new MobInstance(++_ids, new MobDefinition(
            100, name, name == "orc" ? "an orc" : $"a {name}", "Someone is here.", "Desc", 5, "Human", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 100, 0, new List<MobAttack>(), null));
        _world.Population.Enter(mob, room);
        return mob;
    }
}

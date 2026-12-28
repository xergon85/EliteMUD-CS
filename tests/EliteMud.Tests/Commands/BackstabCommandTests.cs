using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;

namespace EliteMud.Tests.Commands;

/// <summary>
/// What a player and the room see when someone types "backstab" (legacy do_backstab, act.offensive.c:205).
/// </summary>
public sealed class BackstabCommandTests : IDisposable
{
    private const int Yard = 1;
    private const int Temple = 2;
    private const int Pit = 3;

    // 20 is within the skill, and gets through any armor; the high one is above any skill
    private const int Lucky = 20;
    private const int Unlucky = 1000;

    private const string HitAGuard = "A guard makes a strange sound as you place a blade in its back!";
    private const string MissAGuard = "A guard quickly avoids your backstab and you nearly cut your own finger!";

    private static readonly SkillId Skill = new(315);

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

    [Fact]
    public async Task Backstab_AGuard_HurtsTheGuard_StartsTheFight_AndWaitsThreeRounds()
    {
        var game = Game(Lucky);
        var thief = Thief(game);
        var onlooker = Player(game, "Onlooker");
        var guard = Mob("guard");

        await game.Type(thief, "backstab guard");

        Assert.Equal(new[] { $"{HitAGuard} [{Damage}]" }, thief.Lines());
        Assert.Equal(
            new[] { "Thief places a blade in the back of a guard, resulting in some strange noises and some blood!" },
            onlooker.Lines());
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

        Assert.Equal(new[] { MissAGuard }, thief.Lines());
        Assert.Equal(guard.MaxHitPoints, guard.HitPoints);
        Assert.Same(guard, thief.Context.Player.Fighting);
        Assert.Equal(3, thief.Context.Player.WaitState);
    }

    /// <summary>6 from the weapon and strength, times 1 below level 10, and up to 5 from 40.</summary>
    [Theory]
    [InlineData(1, 6)]
    [InlineData(9, 6)]
    [InlineData(10, 12)]
    [InlineData(20, 18)]
    [InlineData(30, 24)]
    [InlineData(39, 24)]
    [InlineData(40, 30)]
    [InlineData(50, 30)]
    public async Task TheWeaponsDamage_IsMultipliedByLevel(int level, int damage)
    {
        var game = Game(Lucky);
        var thief = Thief(game, level: level);
        var guard = Mob("guard");

        await game.Type(thief, "backstab guard");

        Assert.Equal(guard.MaxHitPoints - damage, guard.HitPoints);
    }

    // ===== Two checks, asked in order =====

    /// <summary>
    /// The skill's roll first, and only when it passes the roll against armor. Whichever fails, it is the same miss.
    /// </summary>
    [Theory]
    [InlineData(100, 20, true, 1)]
    [InlineData(101, 20, false, 0)]
    [InlineData(1, 1, false, 1)]
    public async Task TheSkillsRoll_AndThenTheArmor_DecideWhetherItHits(int roll, int armorRoll, bool hits, int armorRolls)
    {
        var dice = new ScriptedDice().Then(1, 101, roll).Then(1, 20, armorRoll);
        var game = Game(dice);
        var thief = Thief(game);
        var onlooker = Player(game, "Onlooker");
        var guard = Mob("guard");

        await game.Type(thief, "backstab guard");

        Assert.Equal(new[] { hits ? $"{HitAGuard} [{Damage}]" : MissAGuard }, thief.Lines());
        Assert.StartsWith(
            hits ? "Thief places a blade" : "Thief tries to backstab a guard but nearly cuts his own finger!",
            Assert.Single(onlooker.Lines()));
        Assert.Equal(guard.MaxHitPoints - (hits ? Damage : 0), guard.HitPoints);
        Assert.Equal(armorRolls, dice.Rolls(1, 20));
        Assert.Same(thief.Context.Player, guard.Fighting);
        Assert.Equal(3, thief.Context.Player.WaitState);
    }

    /// <summary>The same dice, and only the armor differs: 100 is none, and -100 is the best there is.</summary>
    [Theory]
    [InlineData(100, true)]
    [InlineData(-100, false)]
    public async Task ArmorCounts(int armorClass, bool hits)
    {
        var game = Game(new ScriptedDice().Then(1, 101, 1).Then(1, 20, 10));
        var thief = Thief(game);
        var guard = Mob("guard", armorClass: armorClass);

        await game.Type(thief, "backstab guard");

        Assert.Equal(guard.MaxHitPoints - (hits ? Damage : 0), guard.HitPoints);
    }

    /// <summary>
    /// Getting better follows the skill's own roll. Whether it happens has dice of its own, which teach someone with a skill
    /// of 1 in 98 of 100 tries, so 20 tries are enough.
    /// </summary>
    [Theory]
    [InlineData(1, true)]
    [InlineData(101, false)]
    public async Task WhoeverPassesTheRoll_CanGetBetter_ThoughTheArmorStopsTheBlow(int roll, bool learns)
    {
        var dice = new ScriptedDice();
        var game = Game(dice);
        var thief = Thief(game);
        var player = thief.Context.Player;
        player.SetSkill(Skill, 1);
        var guard = Mob("guard");

        for (var tries = 0; tries < 20 &&player.GetSkill(Skill) == 1; tries++)
        {
            dice.Then(1, 101, roll).Then(1, 20, 1);
            (player.Fighting, player.Position, player.WaitState) = (null, Position.Standing, 0);
            guard.Fighting = null;
            await game.Type(thief, "backstab guard");
        }

        Assert.Equal(guard.MaxHitPoints, guard.HitPoints);
        Assert.Equal(learns ? 2 : 1, player.GetSkill(Skill));
        Assert.Equal(learns ? "Your skill - backstab - just improved!" : MissAGuard, thief.Lines()[^1]);
    }

    // ===== Someone asleep =====

    /// <summary>Hit whatever the dice say, and twice as hard: they lay down before the fight got them up.</summary>
    [Theory]
    [InlineData(100)]
    [InlineData(0)]
    public async Task ASleepingMob_IsAlwaysHit_AndHarder(int skill)
    {
        var game = Game(new ScriptedDice().Then(1, 101, 101).Then(1, 20, 1));
        var thief = Thief(game);
        thief.Context.Player.SetSkill(Skill, (byte)skill);
        var guard = Mob("guard");
        guard.Position = Position.Sleeping;

        await game.Type(thief, "backstab guard");

        Assert.Equal(new[] { $"{HitAGuard} [{Damage * 2}]" }, thief.Lines());
        Assert.Equal(guard.MaxHitPoints - Damage * 2, guard.HitPoints);
    }

    /// <summary>A player gets on their feet as the fight starts, and still takes what a sleeper does.</summary>
    [Fact]
    public async Task ASleepingPlayer_IsAlwaysHit_AndHarder()
    {
        var game = Game(new ScriptedDice().Then(1, 101, 101).Then(1, 20, 1));
        var thief = Thief(game, Pit);
        var rival = Player(game, "Rival", Pit).Context.Player;
        rival.Position = Position.Sleeping;

        await game.Type(thief, "backstab rival");

        Assert.Equal((100 - Damage * 2, Position.Fighting), (rival.HitPoints, rival.Position));
        Assert.EndsWith($"[{Damage * 2}]", Assert.Single(thief.Lines()));
    }

    // ===== A kill =====

    [Fact]
    public async Task ABackstabThatKills_ReadsAsAKill_AndThenAsAnyDeath()
    {
        var game = Game(Lucky);
        var thief = Thief(game);
        var onlooker = Player(game, "Onlooker");
        var guard = Mob("guard");
        guard.HitPoints = 1;

        await game.Type(thief, "backstab guard");

        var read = thief.Lines();
        Assert.Equal(
            new[]
            {
                $"A guard makes a strange sound, but it is suddenly very silent as you place a blade in its back. [{Damage}]",
                "A guard is dead!  R.I.P."
            },
            read.Take(2));
        Assert.Contains("Your blood freezes as you hear a guard's death cry.", read);
        Assert.Equal(
            new[]
            {
                "Thief places a blade in the back of a guard, resulting in some strange noises, a lot of blood, and a corpse.",
                "A guard is dead!  R.I.P."
            },
            onlooker.Lines().Take(2));
        Assert.DoesNotContain(guard, _world.Population.MobsIn(Yard));
        Assert.Null(thief.Context.Player.Fighting);
        Assert.Equal(3, thief.Context.Player.WaitState);
    }

    [Theory]
    [InlineData(Lucky, "Rival makes a strange sound as you place a blade in his back! [12]",
        "Suddenly, Thief stabs you in the back! [12]",
        "Thief places a blade in the back of Rival, resulting in some strange noises and some blood!")]
    [InlineData(Unlucky, "Rival quickly avoids your backstab and you nearly cut your own finger!",
        "Thief tries to backstab you, but you avoid his!",
        "Thief tries to backstab Rival but nearly cuts his own finger!")]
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

    /// <summary>Its file asks for something worn at Wield first, and a weapon for both hands isn't.</summary>
    [Fact]
    public async Task Backstab_WithAStabbingWeaponForBothHands_IsRefused()
    {
        var game = Game(Lucky);
        var thief = Thief(game, slot: EquipmentSlot.BothHands);
        var guard = Mob("guard");

        await game.Type(thief, "backstab guard");

        AssertRefused(thief, guard, "You need to wield a weapon to make it a success.");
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

    /// <summary>The position comes first, whoever is named.</summary>
    [Theory]
    [InlineData("backstab guard", Position.Sitting, "Maybe you should get on your feet first?")]
    [InlineData("backstab guard", Position.Resting, "Nah... You feel too relaxed to do that..")]
    [InlineData("backstab guard", Position.Sleeping, "In your dreams, or what?")]
    [InlineData("backstab guard", Position.Stunned, "All you can do right now is think about the stars!")]
    [InlineData("backstab nobody", Position.Sitting, "Maybe you should get on your feet first?")]
    [InlineData("backstab thief", Position.Sleeping, "In your dreams, or what?")]
    [InlineData("backstab", Position.Resting, "Nah... You feel too relaxed to do that..")]
    public async Task Backstab_OffYourFeet_IsRefused(string line, Position position, string answer)
    {
        var game = Game(Lucky);
        var thief = Thief(game);
        thief.Context.Player.Position = position;
        var guard = Mob("guard");

        await game.Type(thief, line);

        AssertRefused(thief, guard, answer);
    }

    /// <summary>Out of movement, no skill can be used: position first, then this, then the name and what it requires.</summary>
    [Theory]
    [InlineData("backstab guard", Position.Standing, "You are too exhausted.")]
    [InlineData("backstab nobody", Position.Standing, "You are too exhausted.")]
    [InlineData("backstab guard", Position.Sitting, "Maybe you should get on your feet first?")]
    [InlineData("kick guard", Position.Standing, "You are too exhausted.")]
    [InlineData("bash guard", Position.Standing, "You are too exhausted.")] // without a shield too
    [InlineData("rescue friend", Position.Standing, "You are too exhausted.")]
    [InlineData("track guard", Position.Standing, "You are too exhausted.")]
    public async Task WithoutMovement_NoSkillCanBeUsed(string line, Position position, string answer)
    {
        var game = Game(Lucky);
        var thief = Thief(game);
        Player(game, "Friend");
        thief.Context.Player.SetSkill(new SkillId(325), 100);
        thief.Context.Player.SetSkill(new SkillId(333), 100);
        thief.Context.Player.Position = position;
        thief.Context.Player.Movement = 0;
        var guard = Mob("guard");

        await game.Type(thief, line);

        AssertRefused(thief, guard, answer);
    }

    /// <summary>The last of the movement is enough.</summary>
    [Fact]
    public async Task WithOneMovementLeft_BackstabWorks()
    {
        var game = Game(Lucky);
        var thief = Thief(game);
        thief.Context.Player.Movement = 1;
        var guard = Mob("guard");

        await game.Type(thief, "backstab guard");

        Assert.Equal(guard.MaxHitPoints - Damage, guard.HitPoints);
    }

    /// <summary>Anyone may try, and with a skill of 0 the best roll there is misses whoever is awake.</summary>
    [Fact]
    public async Task Backstab_WithoutTheSkill_AlwaysMissesSomeoneAwake()
    {
        var game = Game(new ScriptedDice().Then(1, 101, 1).Then(1, 20, 20));
        var thief = Thief(game);
        thief.Context.Player.SetSkill(Skill, 0);
        var guard = Mob("guard");

        await game.Type(thief, "backstab guard");

        Assert.Equal(new[] { MissAGuard }, thief.Lines());
        Assert.Equal(guard.MaxHitPoints, guard.HitPoints);
        Assert.Same(guard, thief.Context.Player.Fighting);
        Assert.Equal(3, thief.Context.Player.WaitState);
    }

    private static void AssertRefused(TestConnection thief, ICombatant victim, string answer)
    {
        Assert.Equal(new[] { answer }, thief.Lines());
        Assert.Equal(victim.MaxHitPoints, victim.HitPoints);
        Assert.Null(victim.Fighting);
        Assert.Null(thief.Context.Player.Fighting);
        Assert.Equal(0, thief.Context.Player.WaitState);
    }

    private TestGame Game(int roll) => Game(new FixedRandom(roll));

    private TestGame Game(Random dice)
    {
        var game = new TestGame(_world, dice);
        _disposables.Add(game);
        return game;
    }

    private TestConnection Thief(
        TestGame game, int room = Yard, string? weapon = Stab, int level = 10, EquipmentSlot slot = EquipmentSlot.Wield)
    {
        var thief = Player(game, "Thief", room, level);
        thief.Context.Player.SetSkill(Skill, 100);
        if (weapon is { } damageType)
        {
            thief.Context.Player.Equip(new ObjectInstance(1, new ObjectDefinition(
                1, "blade", "a blade", "A blade is here.", "Desc", "Weapon",
                new List<string> { "Take", "Wield" }, new List<string>(),
                new ObjectDetails { Weapon = new ObjectWeapon(5, 1, DamageType.Find(damageType)!, 10) },
                new List<int>(), 1, 10, new List<IStatModifier>())), slot);
        }

        return thief;
    }

    private TestConnection Player(TestGame game, string name, int room = Yard, int level = 10)
    {
        var connection = game.Connect(
            new PlayerState(++_ids, name, room, level: (byte)level, "warrior", "human", sex: Sex.Male)
            {
                MaxHitPoints = 100, HitPoints = 100
            });
        _disposables.Insert(0, connection);
        return connection;
    }

    private MobInstance Mob(string name, int room = Yard, int armorClass = 10)
    {
        var mob = new MobInstance(++_ids, new MobDefinition(
            100, name, name == "orc" ? "an orc" : $"a {name}", "Someone is here.", "Desc", 5, "Human", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), armorClass, 100, 0, new List<MobAttack>(), null));
        _world.Population.Enter(mob, room);
        return mob;
    }
}

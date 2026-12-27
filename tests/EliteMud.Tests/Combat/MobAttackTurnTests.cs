using EliteMud.Application.Combat;
using EliteMud.Application.Commands;
using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;
using Microsoft.Extensions.DependencyInjection;

namespace EliteMud.Tests.Combat;

/// <summary>
/// A mob attacks the way its file says (docs/intents/53-mob-attacks.md), as the player it fights reads it: the line
/// drawn, a skill used as an attack, and the round after it. The dice show their most unless a test says otherwise, so
/// every blow hits and every skill succeeds.
/// </summary>
public sealed class MobAttackTurnTests : IDisposable
{
    private const int Yard = 1;
    private const int CircleAround = 372;
    private const int Soulhunter = 24006;
    private static readonly SkillId Kick = new(323);
    private static readonly SkillId Bash = new(324);

    private static readonly MobAttack.Blow Claw = new(50, DamageType.Claw, new Dice(1, 4, 0));
    private static readonly MobAttack.Blow Bite = new(50, DamageType.Bite, new Dice(2, 6, 0));

    private readonly List<IDisposable> _disposables = [];
    private readonly ScriptedDice _dice = new();
    private readonly WorldState _world;
    private int _ids;

    public MobAttackTurnTests()
    {
        var yard = new RoomDefinition(Yard, "Yard", "Gravel.", new List<ExitDefinition>());
        _world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition> { [Yard] = yard }),
            new Dictionary<int, MobDefinition>(),
            new Dictionary<int, ObjectDefinition>(),
            new Dictionary<int, List<MobInstance>> { [Yard] = [] },
            new Dictionary<int, List<ObjectInstance>> { [Yard] = [] },
            new List<ZoneDefinition>());
    }

    public void Dispose() => _disposables.ForEach(disposable => disposable.Dispose());

    // ===== Its blow =====

    /// <summary>6d20+30 is 150 at most, and a strength of 18 adds 2. The sword adds its own 1d4, and it still bites.</summary>
    [Theory]
    [InlineData(false, "a wolf bites you hard. [3848/4000 HP]")]
    [InlineData(true, "a wolf bites you hard. [3844/4000 HP]")]
    public async Task AWolfFromAZoneFile_Bites_WithItsFilesDice(bool sword, string read)
    {
        using var zones = new ZoneFolder();
        zones.With([], ["""
            { "Id": 3098, "Name": "wolf", "ShortDescription": "a wolf", "Level": 20, "Race": "Hound",
              "Stats": { "Strength": 18 },
              "Attacks": [{ "Type": "bite", "Chance": 100, "DamageDice": "6d20+30" }] }
            """], []);
        var wolf = Enter(Assert.Single(ContentLoader.LoadFromZoneFiles(zones.Zones).Mobs));
        if (sword)
        {
            wolf.Equip(Item("Weapon", new ObjectDetails { Weapon = new ObjectWeapon(1, 4, DamageType.Slash, 0) }),
                EquipmentSlot.Wield);
        }

        var game = Game();
        var runa = Runa(game, wolf, hitPoints: 4000);

        await Round(game);

        Assert.Equal([read], runa.Lines());
    }

    /// <summary>Its word and its dice come from the same line: 4 for the claw, 12 for the bite.</summary>
    [Theory]
    [InlineData(50, "an orc claws you hard. [96/100 HP]")]
    [InlineData(51, "an orc bites you extremely hard. [88/100 HP]")]
    public async Task TheDrawnBlow_IsTheOneGiven(int roll, string read)
    {
        var game = Game();
        var runa = Runa(game, Orc(Claw, Bite));
        Draw(roll);

        await Round(game);

        Assert.Equal([read], runa.Lines());
    }

    /// <summary>
    /// The real one has circle 20, bite 10 and sting 70. It knows how to circle, but the game doesn't have that yet. Its
    /// bite does 150 and its sting 110, and its strength adds 7.
    /// </summary>
    [Theory]
    [InlineData(20, "The soulhunter bites you hard. [3843/4000 HP]")]
    [InlineData(30, "The soulhunter bites you hard. [3843/4000 HP]")]
    [InlineData(31, "The soulhunter stings you. [3883/4000 HP]")]
    public async Task TheRealSoulhunter_BitesInsteadOfCircling_AndStingsWhenThatIsDrawn(int roll, string read)
    {
        var game = Game();
        var runa = Runa(game, Enter(RealWorld.State.MobDefinitions[Soulhunter]), hitPoints: 4000);
        Draw(roll);

        await Round(game);

        Assert.Equal([read], runa.Lines());
    }

    // ===== A skill as an attack =====

    /// <summary>No code but the skill's own knows it. The mob doesn't give a blow too.</summary>
    [Fact]
    public async Task ASkillUsableAsAnAttack_IsUsed_WithItsOwnMessages()
    {
        var game = Game(new Circle());
        var orc = Orc(new MobAttack.UseSkill(50, new SkillId(CircleAround)), Bite);
        orc.SetProficiency(new SkillId(CircleAround), 100);
        var runa = Runa(game, orc);
        var onlooker = Player(game, "Onlooker");
        Draw(50, 51);

        await Round(game);

        Assert.Equal(["An orc circles around you."], runa.Lines());
        Assert.Equal(["An orc circles around Runa."], onlooker.Lines());
        Assert.Equal(100, runa.Context.Player.HitPoints);

        await Round(game);

        Assert.Equal(["an orc bites you extremely hard. [88/100 HP]"], runa.Lines());
    }

    /// <summary>The first blow in the list, which isn't always the first line, and nobody reads the reason.</summary>
    [Theory]
    [InlineData(false, true, null)]
    [InlineData(true, true, "You have no dagger.")]
    [InlineData(true, false, null)]
    public async Task ASkillTheMobCantUse_BecomesItsFirstBlow(bool knows, bool handled, string? whyNot)
    {
        var game = handled ? Game(new Circle(whyNot)) : Game();
        var orc = Orc(new MobAttack.UseSkill(20, new SkillId(CircleAround)), Bite, Claw);
        if (knows)
        {
            orc.SetProficiency(new SkillId(CircleAround), 100);
        }

        var runa = Runa(game, orc);
        var onlooker = Player(game, "Onlooker");
        Draw(20);

        await Round(game);

        Assert.Equal(["an orc bites you extremely hard. [88/100 HP]"], runa.Lines());
        Assert.Single(onlooker.Lines());
    }

    [Fact]
    public async Task ASpell_BecomesItsFirstBlow()
    {
        var game = Game();
        var runa = Runa(game, Orc(
            new MobAttack.CastSpell(20, new SpellId(28), new MobAttack.SpellNumbers(6, "1d0+75")), Claw));
        Draw(20);

        await Round(game);

        Assert.Equal(["an orc claws you hard. [96/100 HP]"], runa.Lines());
    }

    /// <summary>One that knows no kick bites, however often it draws it.</summary>
    [Theory]
    [InlineData(100, "An orc kicks you! [5]")]
    [InlineData(0, "an orc bites you extremely hard. [88/100 HP]")]
    public async Task AMobThatKnowsKick_Kicks(int proficiency, string read)
    {
        var game = Game();
        var orc = Orc(new MobAttack.UseSkill(50, Kick), Bite);
        orc.SetProficiency(Kick, (byte)proficiency);
        var runa = Runa(game, orc);
        Draw(1);

        await Round(game);

        Assert.Equal([read], runa.Lines());
    }

    /// <summary>
    /// Bash lets a player without the skill try, so the turn itself asks whether the mob knows it.
    /// </summary>
    [Theory]
    [InlineData(100, true, true)]
    [InlineData(100, false, false)]
    [InlineData(0, true, false)]
    public async Task AMobThatKnowsBash_Bashes_IfItHasAShield(int proficiency, bool shield, bool bashes)
    {
        var game = Game();
        var orc = Orc(new MobAttack.UseSkill(50, Bash), Bite);
        orc.SetProficiency(Bash, (byte)proficiency);
        if (shield)
        {
            orc.Equip(Item("Armor"), EquipmentSlot.Shield);
        }

        var runa = Runa(game, orc);
        Draw(1);

        await Round(game);

        Assert.Equal(
            [bashes ? "An orc easily bashes you! [10]" : "an orc bites you extremely hard. [88/100 HP]"], runa.Lines());
        // A player who is hurt is on their feet again at once, whoever bashed them; the round they lose is the sign
        Assert.Equal(bashes ? CombatConstants.PULSE_VIOLENCE : 0, runa.Context.Player.WaitState);
    }

    /// <summary>Every real mob with bash in its list, with what its class and its file give it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EveryRealMobWithBashInItsList_BashesWithAShield_AndGivesABlowWithout(bool shield)
    {
        var game = Game();
        var runa = Player(game, "Runa", hitPoints: 4000);
        var definitions = RealWorld.State.MobDefinitions.Values
            .Where(mob => mob.Attacks.OfType<MobAttack.UseSkill>().Any(attack => attack.Skill == Bash))
            .ToList();
        Assert.NotEmpty(definitions);

        foreach (var definition in definitions)
        {
            var mob = Enter(definition);
            if (shield)
            {
                mob.Equip(Item("Armor"), EquipmentSlot.Shield);
            }

            var player = runa.Context.Player;
            player.HitPoints = 4000;
            player.WaitState = 0;
            player.Position = Position.Resting;
            player.Fighting = mob;
            mob.Fighting = player;
            mob.Position = Position.Fighting;
            var before = definition.Attacks.TakeWhile(attack => attack is not MobAttack.UseSkill { Skill: var skill } || skill != Bash);
            Draw(before.Sum(attack => attack.Chance) + 1);

            await Round(game);

            var read = runa.Lines();
            Assert.NotEmpty(read);
            Assert.True(read.Any(line => line.Contains("bash")) == shield, $"mob {definition.Id}: {string.Join(" | ", read)}");
            CombatCalculator.StopFighting(mob);
            _world.Population.Leave(mob);
        }
    }

    // ===== The round after =====

    /// <summary>A mob's wait doesn't reach past the round, as in legacy.</summary>
    [Fact]
    public async Task AfterAKick_TheMobAttacksInTheNextRound()
    {
        var game = Game();
        var orc = Orc(new MobAttack.UseSkill(50, Kick), Bite);
        orc.SetProficiency(Kick, 100);
        var runa = Runa(game, orc);
        Draw(1, 51);

        await Round(game);
        Assert.Equal(["An orc kicks you! [5]"], runa.Lines());

        // Being hurt gets her up; she rests again, so that she doesn't hit back
        runa.Context.Player.Position = Position.Resting;

        await Round(game);
        Assert.Equal(["an orc bites you extremely hard. [83/100 HP]"], runa.Lines());
    }

    [Fact]
    public async Task AMobThorBashes_ScramblesToItsFeet_AndAttacksInTheRoundAfter()
    {
        var game = Game();
        var orc = Orc(Bite);
        var thor = Basher(game);

        await game.Type(thor, "bash orc");
        Assert.Equal(["You easily bash an orc. [10]"], thor.Lines());
        Assert.Equal(Position.Sitting, orc.Position);

        await Round(game);
        Assert.Equal(Position.Fighting, orc.Position);
        Assert.Contains("An orc scrambles to its feet!", thor.Lines());
        Assert.Equal(1000, thor.Context.Player.HitPoints);

        await Round(game);
        Assert.Equal(988, thor.Context.Player.HitPoints);
    }

    /// <summary>Bashing doesn't keep a mob from ever hitting back.</summary>
    [Fact]
    public async Task AMobThorBashesAsOftenAsHeCan_AttacksInEveryOtherRound()
    {
        var game = Game();
        Orc(Bite);
        var thor = Basher(game);
        var player = thor.Context.Player;
        var bashes = 0;
        var attacked = new List<bool>();

        for (var round = 0; round < 20; round++)
        {
            if (player.WaitState == 0)
            {
                await game.Type(thor, "bash orc");
                Assert.Contains("You easily bash an orc. [10]", thor.Lines());
                bashes++;
            }

            var before = player.HitPoints;
            await Round(game);
            attacked.Add(player.HitPoints < before);
        }

        Assert.Equal(10, bashes);
        Assert.Equal(Enumerable.Range(0, 20).Select(round => round % 2 == 1), attacked);
    }

    // ===== Dice too large for any hit =====

    /// <summary>
    /// With a strength bonus, and doubled against someone asleep. All but the first come to the most that is accepted.
    /// </summary>
    [Theory]
    [InlineData("1500000000")]
    [InlineData("2147483647")]
    [InlineData("1d2147483646+1")]
    [InlineData("32767d65536+65535")]
    public async Task TheLargestDice_AreCappedLikeAnyHit(string dice)
    {
        var game = Game();
        var orc = Orc(new MobAttack.Blow(100, DamageType.Bite, Dice.Parse(dice)!));
        var strong = Enter(orc.Definition with { Stats = orc.Definition.Stats with { Strength = 18 } });
        var runa = Runa(game, strong, hitPoints: 4000);
        runa.Context.Player.Position = Position.Sleeping;

        await Round(game);

        Assert.Equal(3500, runa.Context.Player.HitPoints);
    }

    // ===== The first attack =====

    /// <summary>One draw, in the same place as in the rounds that follow.</summary>
    [Theory]
    [InlineData(50, "An orc kicks you! [5]", 95)]
    [InlineData(51, "an orc bites you extremely hard. [88/100 HP]", 88)]
    public void AMobThatStartsAFight_DrawsTheSameWay(int roll, string read, int hitPoints)
    {
        var game = Game();
        var orc = Orc(new MobAttack.UseSkill(50, Kick), Bite);
        orc.SetProficiency(Kick, 100);
        orc.Position = Position.Standing;
        var runa = Player(game, "Runa");
        Draw(roll);

        game.Run<KillCommand>(orc, "runa");

        Assert.Contains(read, runa.Lines());
        Assert.Equal(hitPoints, runa.Context.Player.HitPoints);
        Assert.Same(runa.Context.Player, orc.Fighting);
        Assert.Equal(1, _dice.Rolls(1, 100));
    }

    [Fact]
    public void TwoAttackSkillsWithOneNumber_AreRefused() =>
        Assert.Throws<InvalidOperationException>(() => new AttackSkills([new Circle(), new Circle()]));

    /// <summary>What circle will be one day: a class of its own, and nothing else changes.</summary>
    private sealed class Circle(string? whyNot = null) : IAttackSkill
    {
        public SkillId Id { get; } = new(CircleAround);

        public string? WhyNot(ICombatant attacker) => whyNot;

        public SkillResult Use(Attack attack) => SkillResult.Succeeded(attack.Messages(
            toAttacker: "You circle around $N.",
            toVictim: "$n circles around you.",
            toOthers: "$n circles around $N."));
    }

    /// <summary>What the next draws show.</summary>
    private void Draw(params int[] rolls) => _dice.Then(1, 100, rolls);

    private static Task Round(TestGame game) =>
        game.Service<GameTickService>().ProcessCombatRoundAsync(CancellationToken.None);

    private TestGame Game(params IAttackSkill[] skills)
    {
        var game = new TestGame(_world, _dice, configure: services =>
        {
            foreach (var skill in skills)
            {
                services.AddSingleton(skill);
            }
        });
        _disposables.Add(game);
        return game;
    }

    /// <summary>In a fight with the mob, but resting, so every line is about the mob's attacks.</summary>
    private TestConnection Runa(TestGame game, MobInstance mob, short hitPoints = 100)
    {
        var runa = Player(game, "Runa", hitPoints);
        runa.Context.Player.Position = Position.Resting;
        runa.Context.Player.Fighting = mob;
        mob.Fighting = runa.Context.Player;
        mob.Position = Position.Fighting;
        return runa;
    }

    /// <summary>Thor, with a shield and the skill, as good as it gets.</summary>
    private TestConnection Basher(TestGame game)
    {
        var thor = Player(game, "Thor", hitPoints: 1000);
        thor.Context.Player.SetSkill(Bash, 100);
        thor.Context.Player.Equip(Item("Armor"), EquipmentSlot.Shield);
        return thor;
    }

    private TestConnection Player(TestGame game, string name, short hitPoints = 100)
    {
        var connection = game.Connect(new PlayerState(++_ids, name, Yard, level: 10, "warrior", "human", sex: 1)
        {
            MaxHitPoints = hitPoints, HitPoints = hitPoints
        });
        _disposables.Insert(0, connection);
        return connection;
    }

    private MobInstance Orc(params MobAttack[] attacks) => Enter(new MobDefinition(
        100, "orc", "an orc", "An orc is here.", "Desc", 10, "Human", "None",
        new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
        new List<string>(), 10, 1000, 0, attacks, null));

    private MobInstance Enter(MobDefinition definition)
    {
        var mob = new MobInstance(++_ids, definition);
        _world.Population.Enter(mob, Yard);
        return mob;
    }

    private static ObjectInstance Item(string type, ObjectDetails? details = null) => new(1, new ObjectDefinition(
        1, "thing", "a thing", "A thing is here.", "Desc", type,
        new List<string>(), new List<string>(), details, new List<int>(), 1, 10, new List<IStatModifier>()));
}

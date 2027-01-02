using EliteMud.Application.Ai;
using EliteMud.Application.Characters;
using EliteMud.Application.Combat;
using EliteMud.Application.Combat.DamageSteps;
using EliteMud.Application.Commands;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Progression;
using EliteMud.Application.Skills;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Server;
using EliteMud.Server.Adapters.Commands.Look;
using EliteMud.Server.Adapters.Commands.Shared;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
namespace EliteMud.Tests.Combat;

/// <summary>
/// One combat round of the tick (legacy perform_violence()), as each player in the room sees it (#42 step 6). Every
/// hit is resolved as a melee hit, then dealt through the shared damage path, as legacy hit() then damage().
/// Fixed dice of 20: a player's to-hit roll against a player is a natural 20 (always hits), bare hands do
/// damroll + 2, and a mob's attack dice roll their maximum.
/// act() capitalizes a line's first letter, after the color code that the victim's hit line starts with, so it reads
/// "A rat bites you", as in legacy (perform_act, comm.c:1719).
/// </summary>
public sealed class CombatTickTests : IDisposable
{
    private const int Room = 3002; // not the temple, where the dead come back
    private const int Escape = 3003;
    private const int Ring = 200;
    private const int Sword = 201;
    private const int Dagger = 202;

    /// <summary>+50 max hit points while worn.</summary>
    private static readonly ObjectDefinition RingOfLife = new(
        Ring, "ring", "a ring of life", "A ring lies here.", "Desc", "Worn",
        new List<string>(), new List<string>(), null, new List<int>(), 1, 100,
        new List<IStatModifier> { new StatModifier<MaxHit>(50) });
    private const int Temple = CharacterStart.StartRoom;

    private static readonly string Content = Path.Combine(RealWorld.RepositoryRoot, "content");

    private readonly WorldState _world;
    private readonly MobInstance _mob;
    private readonly MobInstance _secondMob;
    private readonly TestConnection _fighter;
    private readonly TestConnection _victim;
    private readonly TestConnection _observer;
    private readonly GameTickService _tick;
    private readonly CombatRound _round;
    private readonly FakeLogger<CombatRound> _combatLog = new();
    private readonly FakeLogger<GameTickService> _tickLog = new();
    private readonly SettableRandom _dice = new(20);

    public CombatTickTests()
    {
        var rules = RulesContentLoader.Load(Content).Rules;
        var formulas = new FormulaEvaluator(new Random(1));
        var skills = new SkillMetadataRegistry(ContentLoader.LoadSkills(Content));
        var skillRegistry = new SkillRegistry(skills, formulas);
        var calculator = new CombatCalculator(
            new DodgeSkill(skills, formulas), new ParrySkill(skills, formulas), _dice);
        var experienceService = new ExperienceService(rules, formulas, new Random(1));
        var progression = new PlayerProgression(experienceService, rules, NullLogger<PlayerProgression>.Instance);

        // Level 5, alignment -1000, 400 XP (a 100 kill share); one attack of 2d4 + 1 (9 with fixed dice)
        var mobDefinition = new MobDefinition(
            100, "rat", "a rat", "A rat is here.", "Desc", 5, "Animal", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 100, -1000,
            [new MobAttack.Blow(100, DamageType.Bite, new Dice(2, 4, 1))], null,
            Experience: 400);
        _mob = new MobInstance(1, mobDefinition);
        _secondMob = new MobInstance(2, mobDefinition); // in the arena too, fighting only when a test says so

        // Every way out of the arena leads to the same room, so a flee never depends on the direction rolled
        var exits = Enum.GetValues<Direction>().Select(direction => new ExitDefinition(direction, Escape)).ToList();
        _world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition>
            {
                [Temple] = new(Temple, "Temple", "Desc", new List<ExitDefinition>()),
                [Room] = new(Room, "Arena", "Desc", exits),
                [Escape] = new(Escape, "Alley", "A narrow alley.", new List<ExitDefinition>())
            }),
            new Dictionary<int, MobDefinition> { [100] = mobDefinition },
            new Dictionary<int, ObjectDefinition>
            {
                [Ring] = RingOfLife,
                [Sword] = Weapon(Sword, "a sword", weight: 40, DamageType.Slash),
                [Dagger] = Weapon(Dagger, "a dagger", weight: 16, DamageType.Stab)
            },
            new Dictionary<int, List<MobInstance>>
            {
                [Temple] = new(), [Room] = new() { _mob, _secondMob }, [Escape] = new()
            },
            new Dictionary<int, List<ObjectInstance>> { [Temple] = new(), [Room] = new(), [Escape] = new() },
            new List<ZoneDefinition>());

        _fighter = new TestConnection(1, new PlayerState(1, "Fighter", Room, level: 10, "warrior", "human", sex: Sex.Male)
        {
            HitPoints = 100,
            MaxHitPoints = 100,
            Movement = 100,
            Damroll = 8, // 11 a hit with fixed dice (+1 strength bonus)
            Position = Position.Standing
        });
        _victim = new TestConnection(2, new PlayerState(2, "Victim", Room, level: 5, "warrior", "human", sex: Sex.Male)
        {
            HitPoints = 100,
            MaxHitPoints = 100,
            Movement = 100,
            Experience = 5000,
            Position = Position.Standing
        });
        _observer = new TestConnection(3, new PlayerState(3, "Observer", Room, level: 5, "warrior", "human", sex: Sex.Male));

        var connections = new ConnectionRegistry();
        connections.Add(_fighter.Context);
        connections.Add(_victim.Context);
        connections.Add(_observer.Context);
        foreach (var connection in connections.GetConnections())
        {
            _world.Population.Enter(connection.Player, connection.Player.RoomId);
        }

        var attackRules = AttackRules.Standard(_world);
        var services = new ServiceCollection().BuildServiceProvider();
        var gate = new GameStateGate();
        var stats = new EffectiveStats(rules);
        var things = new Things(_world, Sight.Standard);
        var look = new LookCommandHandler(
            _world, things, new MockScriptEngine(), RulesContent.Empty, new SessionCharacterOutput(connections));
        var saves = new CharacterSaveQueue(services, gate, NullLogger<CharacterSaveQueue>.Instance);
        var departures = new Departures(_world, connections, saves, gate, NullLogger<Departures>.Instance);
        var damage = new CombatDamage(
            calculator,
            new CombatExperience(progression, NullLogger<CombatExperience>.Instance),
            _world,
            new ICombatListener[] { new MobMemory() },
            new FleeCommand(_world, new CombatExperience(progression, NullLogger<CombatExperience>.Instance)),
            stats,
            departures,
            NullLogger<IgnoreCorpse>.Instance);
        var attackStarter = new AttackStarter(attackRules, Sight.Standard);
        var triggerOrBlow = new TriggerOrBlow(
            calculator,
            new AttackSkills([]),
            new MeleeHit(new MeleeRoll(calculator, stats), calculator, damage, stats),
            formulas,
            damage,
            _world,
            things,
            NullLogger<TriggerOrBlow>.Instance);
        _round = new CombatRound(
            _world,
            attackRules,
            Sight.Standard,
            triggerOrBlow,
            new Helpers(_world, attackStarter, triggerOrBlow, NullLogger<Helpers>.Instance),
            calculator,
            skillRegistry,
            _combatLog);
        _tick = new GameTickService(
            TestActMessenger.For(_world, connections),
            services,
            _world,
            _round,
            damage,
            stats,
            new SkillMessageSender(TestActMessenger.For(_world, connections), connections, look),
            saves,
            new MobAiService(
                new MockScriptEngine(), new PathfindingService(), attackStarter, triggerOrBlow,
                new Visible(_world, Sight.Standard), things, new CarryLimits(stats),
                TestActMessenger.For(_world, connections)),
            departures,
            new IdleCharacters(
                _world, TestActMessenger.For(_world, connections), new SessionCharacterOutput(connections),
                departures, NullLogger<IdleCharacters>.Instance),
            gate,
            _tickLog);
    }

    public void Dispose()
    {
        _fighter.Dispose();
        _victim.Dispose();
        _observer.Dispose();
    }

    private PlayerState Fighter => _fighter.Context.Player;
    private PlayerState Victim => _victim.Context.Player;

    /// <summary>Each hits on their own turn, and the mob, which joined last, comes first (legacy perform_violence).</summary>
    [Fact]
    public async Task APlayerAndAMob_HitOnTheirOwnTurns_AndWhoeverJoinedLastComesFirst()
    {
        Fight(Fighter, _mob);
        Fight(_mob, Fighter);

        await Round();

        Assert.Equal(89, _mob.HitPoints);
        Assert.Equal(91, Fighter.HitPoints);
        Assert.Equal(
            new[] { "A rat bites you extremely hard. [91/100 HP]", "You hit a rat extremely hard." },
            _fighter.Lines());
        Assert.Equal(
            new[] { "A rat bites Fighter extremely hard.", "Fighter hits a rat extremely hard." },
            _observer.Lines());
    }

    /// <summary>
    /// A mob joins a fight in whatever position it was in (legacy set_fighting) and spends its first turn getting
    /// into the fighting position (legacy perform_violence, fight.c:1690). From standing that's silent.
    /// </summary>
    [Fact]
    public async Task AMobJustDrawnIntoAFight_SpendsItsTurnGettingReady()
    {
        Fight(Fighter, _mob);
        _mob.Fighting = Fighter;
        _mob.Position = Position.Standing;

        await Round();

        Assert.Equal(Position.Fighting, _mob.Position);
        Assert.Equal(100, Fighter.HitPoints);
        Assert.Equal(new[] { "You hit a rat extremely hard." }, _fighter.Lines());
    }

    /// <summary>A mob knocked down (e.g. bashed) or asleep scrambles up instead of attacking.</summary>
    [Fact]
    public async Task AKnockedDownMob_ScramblesToItsFeet_InsteadOfAttacking()
    {
        Fight(Fighter, _mob);
        _mob.Fighting = Fighter;
        _mob.Position = Position.Sitting;

        await Round();

        Assert.Equal(Position.Fighting, _mob.Position);
        Assert.Equal(100, Fighter.HitPoints);
        Assert.Equal(
            new[] { "A rat scrambles to its feet!", "You hit a rat extremely hard." },
            _fighter.Lines());
        Assert.Equal(
            new[] { "A rat scrambles to its feet!", "Fighter hits a rat extremely hard." },
            _observer.Lines());
    }

    /// <summary>
    /// A player sitting in a fight (e.g. after a failed bash) gets up instead of their first attack (legacy
    /// perform_violence, fight.c:1701).
    /// </summary>
    [Fact]
    public async Task ASittingPlayer_ScramblesToTheirFeet_InsteadOfTheirFirstAttack()
    {
        Fight(Fighter, _mob);
        Fighter.Position = Position.Sitting;

        await Round();

        Assert.Equal(Position.Fighting, Fighter.Position);
        Assert.Equal(100, _mob.HitPoints);
        Assert.Equal(new[] { "You regain your senses and scramble to your feet." }, _fighter.Lines());
        Assert.Equal(new[] { "Fighter scrambles to his feet!" }, _observer.Lines());
    }

    /// <summary>Both sides roll to hit (#48): on a natural 1 the player and the mob both miss.</summary>
    [Fact]
    public async Task APlayerAndAMob_BothMissOnANaturalOne()
    {
        Fight(Fighter, _mob);
        Fight(_mob, Fighter);
        _dice.Value = 1;

        await Round();

        Assert.Equal(100, _mob.HitPoints);
        Assert.Equal(100, Fighter.HitPoints);
        Assert.Equal(
            new[]
            {
                "A rat snaps its teeth after you, but misses. [100/100 HP]",
                "You miss a rat by miles with your hit."
            },
            _fighter.Lines());
        Assert.Equal(
            new[] { "A rat tries to bite Fighter hard, but misses.", "Fighter clumsily misses a rat with his hit." },
            _observer.Lines());
    }

    /// <summary>
    /// A player out of movement doesn't attack (legacy hit(), fight.c:1162); on a 1 in 4 they pant for breath.
    /// </summary>
    [Fact]
    public async Task APlayerOutOfMovement_PantsInsteadOfAttacking()
    {
        Fight(Fighter, _mob);
        Fighter.Movement = 0;
        _dice.Value = 1;

        await Round();

        Assert.Equal(100, _mob.HitPoints);
        Assert.Equal(new[] { "You pant for breath..." }, _fighter.Lines());
        Assert.Equal(new[] { "Fighter pants for breath." }, _observer.Lines());
    }

    [Theory]
    [InlineData(304, 2)]
    [InlineData(326, 3)]
    [InlineData(327, 4)]
    [InlineData(328, 3)]
    public async Task ExtraAttacks_UseOnlyTheirLegacySkills(int granted, int swings)
    {
        Fight(Fighter, _mob);
        // Give the earlier attack skills for the third and fourth swing.
        if (granted != 304)
        {
            Fighter.SetSkill(new SkillId(304), 100);
        }
        if (granted >= 327)
        {
            Fighter.SetSkill(new SkillId(326), 100);
        }
        Fighter.SetSkill(new SkillId(granted), 100);

        await Round();

        Assert.Equal(swings, _fighter.Lines().Count);
        Assert.Empty(Fighter.GetAllSkillgainTimes());
        Assert.Equal(granted == 328 ? 100 : 0, Fighter.GetSkill(new SkillId(328)));
    }

    /// <summary>
    /// The dual-wield attack (the fifth) swings the held weapon: a round with the main hand and the off hand costs
    /// each weapon's weight / 8 (legacy hit(), fight.c:1244), and each blow has its own weapon's word. A sword or dagger
    /// does 13: 1d4 rolling 4, damroll 8 and strength 1.
    /// </summary>
    [Fact]
    public async Task TheDualAttack_SwingsTheHeldWeapon()
    {
        Fight(Fighter, _mob);
        Fighter.SetSkill(new SkillId(317), 100); // the dice of 20 are under 100: the dual attack happens
        Fighter.Equip(_world.CreateObjectInstance(Sword)!, EquipmentSlot.Wield);
        Fighter.Equip(_world.CreateObjectInstance(Dagger)!, EquipmentSlot.Hold);

        await Round();

        Assert.Equal(100 - 40 / 8 - 16 / 8, Fighter.Movement);
        Assert.Equal(
            new[]
            {
                "You massacre a rat to small fragments with your slash.",
                "You massacre a rat to small fragments with your pierce."
            },
            _fighter.Lines());
        Assert.Equal(
            new[]
            {
                "Fighter massacres a rat to small fragments with their slash.",
                "Fighter massacres a rat to small fragments with their pierce."
            },
            _observer.Lines());
    }

    /// <summary>
    /// A mob that bites does so with a sword in its hand too. The sword's dice still count: 4 more than its 9.
    /// </summary>
    [Fact]
    public async Task AMobWithASword_StillBites()
    {
        _mob.Equip(_world.CreateObjectInstance(Sword)!, EquipmentSlot.Wield);
        Fight(_mob, Victim);

        await Round();

        Assert.Equal(
            new[] { "A rat massacres you to small fragments with their bite. [87/100 HP]" }, _victim.Lines());
        Assert.Equal(
            new[] { "A rat massacres Victim to small fragments with their bite." }, _observer.Lines());
    }

    [Fact]
    public async Task PlayerKillingAMob_LeavesACorpse_AndGivesKillExperience()
    {
        Fight(_mob, Fighter);
        Fight(Fighter, _mob); // joined last, so the mob is dead before its turn
        _mob.HitPoints = 5;

        await Round();

        Assert.DoesNotContain(_mob, _world.Population.MobsIn(Room));
        Assert.Contains(_world.GetObjectsInRoom(Room), obj => obj.Definition.Name.Contains("corpse"));
        Assert.Null(Fighter.Fighting);
        Assert.Equal(62, Fighter.Alignment);
        Assert.Equal(
            new[]
            {
                "You hit a rat hard -- too hard it seems.",
                "A rat is dead!  R.I.P.",
                "You receive 100 experience points.",
                "Your blood freezes as you hear a rat's death cry."
            },
            _fighter.Lines());
        Assert.Equal(
            new[]
            {
                "Fighter kills a rat with his hit.",
                "A rat is dead!  R.I.P.",
                "Your blood freezes as you hear a rat's death cry."
            },
            _observer.Lines());
    }

    /// <summary>A player hit by a mob fights back (legacy set_fighting in damage()).</summary>
    [Fact]
    public async Task MobHittingAPlayer_TheyFightBack()
    {
        Fight(_mob, Victim);

        await Round();

        Assert.Equal(91, Victim.HitPoints);
        Assert.Same(_mob, Victim.Fighting);
        Assert.Equal(new[] { "A rat bites you extremely hard. [91/100 HP]" }, _victim.Lines());
        Assert.Equal(new[] { "A rat bites Victim extremely hard." }, _observer.Lines());
    }

    /// <summary>
    /// Once their target is dead, the next mob that hits a player becomes their target (legacy: damage() starts a
    /// fight for whoever has none).
    /// </summary>
    [Fact]
    public async Task AfterTheirTargetDies_APlayerFightsTheNextMobThatHitsThem()
    {
        Fight(_secondMob, Fighter);
        Fight(_mob, Fighter);
        Fight(Fighter, _mob); // joined last, and goes first
        _mob.HitPoints = 5;

        await Round();

        Assert.DoesNotContain(_mob, _world.Population.MobsIn(Room));
        Assert.Same(_secondMob, Fighter.Fighting);
        Assert.Equal(91, Fighter.HitPoints);
    }

    [Fact]
    public async Task MobKillingAPlayer_LeavesACorpse_AndTakesThemOutOfTheGame()
    {
        Fight(_mob, Victim);
        Victim.HitPoints = -5; // the 9 of the bite kills

        await Round();

        Assert.Contains(_world.GetObjectsInRoom(Room), obj => obj.Definition.Name.Contains("corpse"));
        Assert.DoesNotContain(Victim, _world.Population.Players);
        Assert.Equal((Temple, 1, Position.Standing), (Victim.RoomId, Victim.HitPoints, Victim.Position));
        Assert.Equal(5000 - 3333, Victim.Experience);
        Assert.Null(_mob.Fighting);
        Assert.Equal(
            new[]
            {
                "A rat lunges at you and snaps its teeth into your throat.",
                "You are dead!  Sorry...",
                "You lose 3333 experience points."
            },
            _victim.Lines());
        Assert.Equal(
            new[]
            {
                "A rat bites off Victim's head.",
                "Victim is dead!  R.I.P.",
                "Your blood freezes as you hear Victim's death cry."
            },
            _observer.Lines());
    }

    /// <summary>The mob goes first, and the attacks the victim had coming never do.</summary>
    [Fact]
    public async Task APlayerWhoIsKilled_GivesNoMoreBlows()
    {
        Fight(Victim, _mob);
        Fight(_mob, Victim);
        Victim.HitPoints = -5;
        foreach (var skill in new[] { 304, 326, 327 })
        {
            Victim.SetSkill(new SkillId(skill), 100);
        }

        await Round();

        Assert.DoesNotContain(Victim, _world.Population.Players);
        Assert.Equal(100, _mob.HitPoints);
        Assert.Null(_mob.Fighting);
        Assert.Empty(_combatLog.Collector.GetSnapshot());
    }

    /// <summary>
    /// The killing hit reads the same whatever max hit points the victim's gear gave them, and shows none.
    /// </summary>
    [Fact]
    public async Task MobKillingAPlayerWithGear_ShowsNoHitPoints()
    {
        var ring = _world.CreateObjectInstance(Ring)!;
        Victim.Equip(ring, EquipmentSlot.FingerRight);
        Fight(_mob, Victim);
        Victim.HitPoints = -5;

        await Round();

        Assert.Equal(Temple, Victim.RoomId);
        Assert.Equal("A rat lunges at you and snaps its teeth into your throat.", _victim.Lines()[0]);
    }

    /// <summary>The stunned fight on; only below stunned does the fight stop (legacy damage(), fight.c:1026).</summary>
    [Fact]
    public async Task MobStunningAPlayer_TellsThemAndTheRoom_AndBothFightOn()
    {
        Fight(Victim, _mob);
        Fight(_mob, Victim); // joined last, so its hit comes before the victim's turn
        Victim.HitPoints = 8; // the 9 of the bite leaves -1: stunned

        await Round();

        Assert.Equal(Position.Stunned, Victim.Position);
        Assert.Same(_mob, Victim.Fighting);
        Assert.Same(Victim, _mob.Fighting);
        Assert.Equal(
            new[]
            {
                "A rat bites you extremely hard. [-1/100 HP]",
                "You're stunned, but will probably regain consciousness again."
            },
            _victim.Lines());
        Assert.Equal(
            new[]
            {
                "A rat bites Victim extremely hard.",
                "Victim is stunned, but will probably regain consciousness again."
            },
            _observer.Lines());
    }

    [Fact]
    public async Task MobHittingAPlayerBelowTheirWimpy_MakesThemFlee()
    {
        Fight(_mob, Victim);
        Victim.WimpyLevel = 20;
        Victim.HitPoints = 25; // the 9 of the bite leaves 16

        await Round();

        Assert.Equal(Escape, Victim.RoomId);
        Assert.Null(Victim.Fighting);
        Assert.Null(_mob.Fighting);
        Assert.Equal(
            new[]
            {
                "A rat bites you extremely hard. [16/100 HP]",
                "You wish that your wounds would stop BLEEDING so much!",
                "You wimp out, and attempt to flee!",
                "You flee head over heels.",
                "Alley",
                "A narrow alley.",
                "[Exits: None!]"
            },
            _victim.Lines());
        Assert.Equal(
            new[] { "A rat bites Victim extremely hard.", "Victim panics, and attempts to flee." },
            _observer.Lines());
    }

    /// <summary>
    /// An opponent who left the room ends the fight on both sides, without a hit (legacy perform_violence).
    /// </summary>
    [Fact]
    public async Task AnOpponentWhoLeft_EndsTheFight()
    {
        Fight(Fighter, _mob);
        Fight(_mob, Fighter);
        _world.Population.Move(_mob, Escape);

        await Round();

        Assert.Null(Fighter.Fighting);
        Assert.Null(_mob.Fighting);
        Assert.Equal(100, _mob.HitPoints);
        Assert.Equal(100, Fighter.HitPoints);
        Assert.Equal(new[] { "Your opponent has left." }, _fighter.Lines());
    }

    [Fact]
    public void ASpellThatWearsOff_TellsOnlyThatPlayer()
    {
        Fighter.AddAffect(TestAffects.Armor(hours: 0));

        _tick.ProcessAffects();

        Assert.Equal(new[] { "You feel less protected." }, _fighter.Lines());
        Assert.Empty(_observer.Lines());
    }

    [Fact]
    public async Task PlayerHittingAPlayer_TheyFightBack()
    {
        Fight(Fighter, Victim);

        await Round();

        Assert.Equal(89, Victim.HitPoints);
        Assert.Same(Fighter, Victim.Fighting);
        Assert.Equal(new[] { "You hit Victim extremely hard." }, _fighter.Lines());
        Assert.Equal(new[] { "Fighter hits you extremely hard. [89/100 HP]" }, _victim.Lines());
        Assert.Equal(new[] { "Fighter hits Victim extremely hard." }, _observer.Lines());
    }

    [Fact]
    public async Task PlayerKillingAPlayer_LeavesACorpse_AndTakesThemOutOfTheGame()
    {
        Fight(Fighter, Victim);
        Victim.HitPoints = -5; // the 11 of the hit kills

        await Round();

        Assert.Contains(_world.GetObjectsInRoom(Room), obj => obj.Definition.Name.Contains("corpse"));
        Assert.DoesNotContain(Victim, _world.Population.Players);
        Assert.Equal((Temple, 1), (Victim.RoomId, Victim.HitPoints));
        Assert.Equal(5000 - 3333, Victim.Experience);
        Assert.Null(Fighter.Fighting);
        Assert.Equal(
            new[]
            {
                "You hit Victim hard -- too hard it seems.",
                "Victim is dead!  R.I.P.",
                "You receive 1250 experience points.",
                "Your blood freezes as you hear Victim's death cry."
            },
            _fighter.Lines());
        Assert.Equal(
            new[]
            {
                "You get hit with such force that your soul is rendered useless.",
                "You are dead!  Sorry...",
                "You lose 3333 experience points."
            },
            _victim.Lines());
        Assert.Equal(
            new[]
            {
                "Fighter kills Victim with his hit.",
                "Victim is dead!  R.I.P.",
                "Your blood freezes as you hear Victim's death cry."
            },
            _observer.Lines());
    }

    /// <summary>A turn that fails is logged as an error, with the exception, and the round goes on.</summary>
    [Fact]
    public async Task ATurnThatFails_IsLoggedAsAnError_AndTheRoundGoesOn()
    {
        Fight(Fighter, _mob);
        Fight(_mob, Fighter);
        var failure = new InvalidOperationException("broken");

        await _round.RunAsync((_, actor) => ReferenceEquals(actor, Fighter) ? throw failure : Task.CompletedTask);

        var error = Assert.Single(_combatLog.Collector.GetSnapshot());
        Assert.Equal(LogLevel.Error, error.Level);
        Assert.Equal("[Combat] Error processing combat for Fighter", error.Message);
        Assert.Same(failure, error.Exception);
        Assert.Equal(91, Fighter.HitPoints); // the mob's turn still came
    }

    /// <summary>The line every regeneration tick writes is Debug, which the server doesn't show.</summary>
    [Fact]
    public void TheRegenerationTickLine_IsDebug()
    {
        Fighter.HitPoints = 50;

        _tick.ProcessRegeneration();

        var line = Assert.Single(_tickLog.Collector.GetSnapshot());
        Assert.Equal(LogLevel.Debug, line.Level);
        Assert.StartsWith("[Regen] Tick #", line.Message);
    }

    /// <summary>The attacker fights the victim; the victim only fights back when the test says so.</summary>
    private static void Fight(ICombatant attacker, ICombatant victim)
    {
        attacker.Fighting = victim;
        attacker.Position = Position.Fighting;
    }

    private Task Round() => _tick.ProcessCombatRoundAsync(CancellationToken.None);

    private static ObjectDefinition Weapon(int id, string name, int weight, DamageType damageType) =>
        new(id, name, name, $"{name} lies here.", "Desc", "Weapon",
            new List<string>(), new List<string>(),
            new ObjectDetails { Weapon = new ObjectWeapon(1, 4, damageType, 0) },
            new List<int>(), weight, 100, new List<IStatModifier>());
}

/// <summary>Dice that roll one value, which a test can change.</summary>
internal sealed class SettableRandom : Random
{
    public SettableRandom(int value)
    {
        Value = value;
    }

    public int Value { get; set; }

    public override int Next(int minValue, int maxValue) => Math.Clamp(Value, minValue, maxValue - 1);

    public override int Next(int maxValue) => Math.Clamp(Value, 0, maxValue - 1);
}

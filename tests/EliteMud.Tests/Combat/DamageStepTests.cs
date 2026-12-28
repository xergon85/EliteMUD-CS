using EliteMud.Application.Combat;
using EliteMud.Application.Combat.DamageSteps;
using EliteMud.Application.Commands;
using EliteMud.Application.Progression;
using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Server;
using EliteMud.Tests.Server;
using EliteMud.Tests.Spells;
using Microsoft.Extensions.Logging.Abstractions;

namespace EliteMud.Tests.Combat;

/// <summary>
/// Each step of <see cref="CombatDamage"/> on its own (#42). <see cref="DamagePathTests"/> covers them together, as
/// each damage source sees them.
/// </summary>
public class DamageStepTests
{
    private const int Room = 3002;
    private const int Temple = CharacterStart.StartRoom;

    private static readonly string Content = Path.Combine(RealWorld.RepositoryRoot, "content");

    private readonly CombatCalculator _calculator;
    private readonly CombatExperience _experience;
    private readonly RulesContent _rules;
    private readonly PlayerProgression _progression;
    private readonly WorldState _world;
    private readonly MobInstance _mob;
    private readonly PlayerState _player;
    private readonly PlayerState _victim;

    public DamageStepTests()
    {
        var rules = RulesContentLoader.Load(Content).Rules;
        _rules = rules;
        var formulas = new FormulaEvaluator(new Random(1));
        var skills = new SkillMetadataRegistry(ContentLoader.LoadSkills(Content));
        _calculator = new CombatCalculator(new DodgeSkill(skills, formulas), new ParrySkill(skills, formulas));
        var experienceService = new ExperienceService(rules, formulas, new Random(1));
        _progression = new PlayerProgression(experienceService, rules, NullLogger<PlayerProgression>.Instance);
        _experience = new CombatExperience(_progression, experienceService, NullLogger<CombatExperience>.Instance);

        // Level 5, alignment -1000, 400 XP: a neutral killer moves 62 towards good and takes 100
        var mobDefinition = new MobDefinition(
            100, "rat", "a rat", "A rat is here.", "Desc", 5, "Animal", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 100, -1000, new List<MobAttack>(), null,
            Experience: 400);
        _mob = new MobInstance(1, mobDefinition);

        _world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition>
            {
                [Temple] = new(Temple, "Temple", "Desc", new List<ExitDefinition>()),
                // Every way out of the arena leads to the temple, so a flee never depends on the direction rolled
                [Room] = new(Room, "Arena", "Desc",
                    Enum.GetValues<Direction>().Select(direction => new ExitDefinition(direction, Temple)).ToList())
            }),
            new Dictionary<int, MobDefinition> { [100] = mobDefinition },
            new Dictionary<int, ObjectDefinition>(),
            new Dictionary<int, List<MobInstance>> { [Temple] = new(), [Room] = new() { _mob } },
            new Dictionary<int, List<ObjectInstance>> { [Temple] = new(), [Room] = new() },
            new List<ZoneDefinition>());

        _player = new PlayerState(1, "Tester", Room, level: 10, "warrior", "human", sex: Sex.Male)
        {
            Position = Position.Standing
        };
        _victim = new PlayerState(2, "Victim", Room, level: 5, "warrior", "human", sex: Sex.Male)
        {
            HitPoints = 100,
            MaxHitPoints = 100,
            Experience = 5000,
            Position = Position.Standing
        };
        _world.Population.Enter(_player, Room);
        _world.Population.Enter(_victim, Room);
    }

    [Fact]
    public void TheStepsRunInLegacyOrder()
    {
        var damage = new CombatDamage(
            _calculator,
            _experience,
            _world,
            Array.Empty<ICombatListener>(),
            new FleeCommand(_world, _experience),
            Stats,
            new WorldOnlyWayOut(_world),
            NullLogger<IgnoreCorpse>.Instance);

        Assert.Equal(
            new[]
            {
                typeof(IgnoreCorpse),
                typeof(StartFighting),
                typeof(NotifyHurt),
                typeof(CapDamage),
                typeof(LoseHitPoints),
                typeof(UpdatePosition),
                typeof(Fall),
                typeof(PositionMessages),
                typeof(Wimpy),
                typeof(StopFightingBelowStunned),
                typeof(Kill),
                typeof(DeathCry),
                typeof(PlayerDeath),
                typeof(MobDeath)
            },
            damage.Steps.Select(step => step.GetType()));
    }

    [Fact]
    public void IgnoreCorpse_StopsAHitOnSomeoneAlreadyDead()
    {
        _victim.Position = Position.Dead;
        var context = Hit(_player, _victim, 50);

        new IgnoreCorpse(NullLogger<IgnoreCorpse>.Instance).Apply(context);

        Assert.True(context.Stopped);
        Assert.Equal(0, context.Damage);
    }

    [Fact]
    public void IgnoreCorpse_LetsAHitOnTheLivingThrough()
    {
        _victim.Position = Position.MortallyWounded;
        var context = Hit(_player, _victim, 50);

        new IgnoreCorpse(NullLogger<IgnoreCorpse>.Instance).Apply(context);

        Assert.False(context.Stopped);
        Assert.Equal(50, context.Damage);
    }

    [Fact]
    public void StartFighting_StartsTheFightBothWays_EvenOnAMiss()
    {
        new StartFighting(_calculator).Apply(Hit(_player, _mob, 0));

        Assert.Same(_mob, _player.Fighting);
        Assert.Same(_player, _mob.Fighting);
    }

    [Fact]
    public void StartFighting_LeavesSomeoneAlreadyFightingOnTheirOpponent()
    {
        _calculator.SetFighting(_mob, _victim);

        new StartFighting(_calculator).Apply(Hit(_player, _mob, 10));

        Assert.Same(_mob, _player.Fighting);
        Assert.Same(_victim, _mob.Fighting);
    }

    [Fact]
    public void StartFighting_NoFightWithYourself()
    {
        new StartFighting(_calculator).Apply(Hit(_player, _player, 10));

        Assert.Null(_player.Fighting);
    }

    [Fact]
    public void NotifyHurt_TellsEveryListener_ButNotAboutHurtingYourself()
    {
        var listener = new RecordingListener();
        var step = new NotifyHurt(new[] { listener });

        step.Apply(Hit(_player, _mob, 0));
        step.Apply(Hit(_player, _player, 10));

        Assert.Equal(new[] { (_player as ICombatant, _mob as ICombatant) }, listener.Hurts);
    }

    [Theory]
    [InlineData(600, 500)]
    [InlineData(-5, 0)]
    [InlineData(50, 50)]
    public void CapDamage_KeepsDamageBetween0And500(int damage, int capped)
    {
        var context = Hit(_player, _mob, damage);

        new CapDamage().Apply(context);

        Assert.Equal(capped, context.Damage);
    }

    [Fact]
    public void LoseHitPoints_TakesTheHitPoints_AndGivesDamageExperience()
    {
        _player.Experience = 0;

        new LoseHitPoints(_experience).Apply(Hit(_player, _mob, 30));

        Assert.Equal(70, _mob.HitPoints);
        Assert.Equal(5 * 30 / 2, _player.Experience);
    }

    [Theory]
    [InlineData(0, Position.Stunned, false)]
    [InlineData(-4, Position.Incapacitated, false)]
    [InlineData(-8, Position.MortallyWounded, false)]
    [InlineData(-11, Position.Dead, true)]
    public void UpdatePosition_APlayersPositionFollowsTheirHitPoints(int hitPoints, Position position, bool died)
    {
        _victim.HitPoints = (short)hitPoints;
        var context = Hit(_player, _victim, 10);

        new UpdatePosition(_calculator).Apply(context);

        Assert.Equal(position, _victim.Position);
        Assert.Equal(died, context.VictimDied);
    }

    /// <summary>
    /// Damage gets nobody up who has hit points left, the stunned included: they get up in the round. Only those worse
    /// than stunned, with hit points above 0 again, do.
    /// </summary>
    [Theory]
    [InlineData(Position.Standing, Position.Standing)]
    [InlineData(Position.Fighting, Position.Fighting)]
    [InlineData(Position.Sitting, Position.Sitting)]
    [InlineData(Position.Resting, Position.Resting)]
    [InlineData(Position.Sleeping, Position.Sleeping)]
    [InlineData(Position.Stunned, Position.Stunned)]
    [InlineData(Position.Incapacitated, Position.Standing)]
    [InlineData(Position.MortallyWounded, Position.Standing)]
    public void UpdatePosition_AboveZero_AConsciousPlayerStaysAsTheyAre(Position before, Position after)
    {
        _victim.HitPoints = 1;
        _victim.Position = before;

        new UpdatePosition(_calculator).Apply(Hit(_player, _victim, 10));

        Assert.Equal(after, _victim.Position);
    }

    [Theory]
    [InlineData(Position.Sitting)]
    [InlineData(Position.Stunned)]
    public void Fall_PutsPlayersAndMobsWhereTheHitKnocksThem(Position position)
    {
        new Fall().Apply(new DamageContext(_player, _victim, 10, position));
        new Fall().Apply(new DamageContext(_player, _mob, 10, position));

        Assert.Equal((position, position), (_victim.Position, _mob.Position));
    }

    [Theory]
    [InlineData(Position.Stunned)]
    [InlineData(Position.Incapacitated)]
    [InlineData(Position.MortallyWounded)]
    [InlineData(Position.Dead)]
    public void Fall_LeavesTheStunnedAndWorseWhereTheyAre(Position position)
    {
        _victim.Position = position;

        new Fall().Apply(new DamageContext(_player, _victim, 10, Position.Sitting));

        Assert.Equal(position, _victim.Position);
    }

    [Fact]
    public void Fall_AnOrdinaryHit_KnocksNobodyDown()
    {
        new Fall().Apply(Hit(_player, _victim, 10));

        Assert.Equal(Position.Standing, _victim.Position);
    }

    [Fact]
    public void UpdatePosition_AMobDiesAtZeroHitPoints()
    {
        _mob.HitPoints = 0;
        var context = Hit(_player, _mob, 10);

        new UpdatePosition(_calculator).Apply(context);

        Assert.Equal(Position.Dead, _mob.Position);
        Assert.True(context.VictimDied);
    }

    [Fact]
    public void UpdatePosition_AMissNeverKills()
    {
        _mob.HitPoints = 0;
        var context = Hit(_player, _mob, 0);

        new UpdatePosition(_calculator).Apply(context);

        Assert.Equal(Position.Standing, _mob.Position);
        Assert.False(context.VictimDied);
    }

    [Fact]
    public void PositionMessages_TellTheVictimAndTheRoom()
    {
        _victim.Position = Position.Incapacitated;
        var context = Hit(_player, _victim, 10);

        new PositionMessages(Stats).Apply(context);

        Assert.Equal(
            new[]
            {
                "A:$N is incapacitated and will slowly die, if not aided.",
                "O:$N is incapacitated and will slowly die, if not aided.",
                "V:You are incapacitated and will slowly die, if not aided."
            },
            Lines(context));
    }

    [Fact]
    public void PositionMessages_HurtingYourself_TellsTheRoomButNotYouTwice()
    {
        _victim.Position = Position.Stunned;
        var context = Hit(_victim, _victim, 10);

        new PositionMessages(Stats).Apply(context);

        Assert.Equal(
            new[]
            {
                "O:$N is stunned, but will probably regain consciousness again.",
                "V:You're stunned, but will probably regain consciousness again."
            },
            Lines(context));
    }

    [Fact]
    public void PositionMessages_ABleedingPlayerIsToldEvenOnAMiss()
    {
        _victim.HitPoints = 10;
        var context = Hit(_player, _victim, 0);

        new PositionMessages(Stats).Apply(context);

        Assert.Equal(new[] { "V:You wish that your wounds would stop BLEEDING so much!" }, Lines(context));
    }

    [Fact]
    public void PositionMessages_NoneForAMob()
    {
        _mob.HitPoints = 1;
        var context = Hit(_player, _mob, 99);

        new PositionMessages(Stats).Apply(context);

        Assert.Empty(context.Messages);
    }

    [Fact]
    public void StopFightingBelowStunned_TheIncapacitatedStop_TheirAttackerFightsOn()
    {
        _calculator.SetFighting(_player, _victim);
        _calculator.SetFighting(_victim, _player);
        _victim.Position = Position.Incapacitated;

        new StopFightingBelowStunned().Apply(Hit(_player, _victim, 10));

        Assert.Null(_victim.Fighting);
        Assert.Same(_victim, _player.Fighting);
    }

    [Fact]
    public void StopFightingBelowStunned_TheStunnedFightOn()
    {
        _calculator.SetFighting(_victim, _player);
        _victim.Position = Position.Stunned;

        new StopFightingBelowStunned().Apply(Hit(_player, _victim, 10));

        Assert.Same(_player, _victim.Fighting);
    }

    [Fact]
    public void Wimpy_BelowTheirWimpy_APlayerFleesInsideTheHit_AndSeesWhereTheyWent()
    {
        _calculator.SetFighting(_player, _victim);
        _calculator.SetFighting(_victim, _player);
        _victim.WimpyLevel = 20;
        _victim.HitPoints = 19;

        var context = Hit(_player, _victim, 10);
        Wimpy().Apply(context);

        Assert.Equal(Temple, _victim.RoomId);
        Assert.Null(_victim.Fighting);
        Assert.Null(_player.Fighting); // the attacker's next attack finds no one
        Assert.Equal(
            new[]
            {
                "V:You wimp out, and attempt to flee!",
                "A:$N panics, and attempts to flee.",
                "O:$N panics, and attempts to flee.",
                "V:You flee head over heels.",
                "V:"
            },
            Lines(context));
        Assert.Equal(SkillMessageTarget.VictimLooks, context.Messages[^1].Target);
    }

    [Fact]
    public void Wimpy_WithNoWayOut_Panics()
    {
        _world.Population.Move(_victim, Temple); // no exits
        _victim.WimpyLevel = 20;
        _victim.HitPoints = 19;

        var context = Hit(_player, _victim, 10);
        Wimpy().Apply(context);

        Assert.Equal(Temple, _victim.RoomId);
        Assert.Equal(
            new[] { "V:You wimp out, and attempt to flee!", "V:PANIC!  You couldn't escape!" },
            Lines(context));
    }

    /// <summary>The same answer as to the typed command, and nobody else is told.</summary>
    [Theory]
    [InlineData(Position.Sitting)]
    [InlineData(Position.Resting)]
    [InlineData(Position.Sleeping)]
    public void Wimpy_OffTheirFeet_TheyCantFlee(Position position)
    {
        _victim.WimpyLevel = 20;
        _victim.HitPoints = 19;
        _victim.Position = position;

        var context = Hit(_player, _victim, 10);
        Wimpy().Apply(context);

        Assert.Equal((Room, position, 5000), (_victim.RoomId, _victim.Position, _victim.Experience));
        Assert.Equal(
            new[] { "V:You wimp out, and attempt to flee!", "V:You are in pretty bad shape, unable to flee!" },
            Lines(context));
    }

    [Theory]
    [InlineData(20, Position.Fighting, false)] // at their wimpy level, not below it
    [InlineData(19, Position.Stunned, false)] // too hurt to flee
    [InlineData(19, Position.Fighting, true)] // hurting yourself
    public void Wimpy_StaysPut(int hitPoints, Position position, bool selfInflicted)
    {
        _victim.WimpyLevel = 20;
        _victim.HitPoints = (short)hitPoints;
        _victim.Position = position;

        var context = Hit(selfInflicted ? _victim : _player, _victim, 10);
        Wimpy().Apply(context);

        Assert.Equal(Room, _victim.RoomId);
        Assert.Empty(context.Messages);
    }

    [Fact]
    public void Kill_DoesNothingWhileTheVictimLives()
    {
        _calculator.SetFighting(_player, _mob);
        var context = Hit(_player, _mob, 10);

        Kill(new RecordingListener()).Apply(context);

        Assert.Same(_mob, _player.Fighting);
        Assert.Empty(context.Messages);
    }

    [Fact]
    public void Kill_EndsTheFight_MovesAlignment_GivesKillExperience_ThenTheDeathLines()
    {
        _calculator.SetFighting(_player, _mob);
        _calculator.SetFighting(_mob, _player);
        _mob.Position = Position.Dead;
        var listener = new RecordingListener();
        var context = Died(Hit(_player, _mob, 10));

        Kill(listener).Apply(context);

        Assert.Null(_player.Fighting);
        Assert.Null(_mob.Fighting);
        Assert.Equal(62, _player.Alignment);
        Assert.True(_player.SaveRequested);
        Assert.Equal(new[] { (_player as ICombatant, _mob as ICombatant) }, listener.Kills);
        Assert.Equal(
            new[] { "A:$N is dead!  R.I.P.", "O:$N is dead!  R.I.P.", "A:You receive 100 experience points." },
            Lines(context));
    }

    [Fact]
    public void Kill_YourselfEarnsNothing()
    {
        _victim.Position = Position.Dead;
        var context = Died(Hit(_victim, _victim, 10));

        Kill(new RecordingListener()).Apply(context);

        Assert.Equal(5000, _victim.Experience);
        Assert.Equal(0, _victim.Alignment);
        Assert.Equal(new[] { "O:$N is dead!  R.I.P.", "V:You are dead!  Sorry..." }, Lines(context));
    }

    [Fact]
    public void DeathCry_NobodyCriesOutWhileTheVictimLives()
    {
        var context = Hit(_player, _victim, 10);

        new DeathCry().Apply(context);

        Assert.Empty(context.Messages);
    }

    /// <summary>The same for a mob and a player: the killer, the room and next door each hear it.</summary>
    [Fact]
    public void DeathCry_IsHeardInTheRoomAndNextDoor_WhoeverDied()
    {
        foreach (var victim in new ICombatant[] { _mob, _victim })
        {
            var context = Died(Hit(_player, victim, 10));

            new DeathCry().Apply(context);

            Assert.Equal(
                new[]
                {
                    "A:Your blood freezes as you hear $N's death cry.",
                    "O:Your blood freezes as you hear $N's death cry.",
                    "N:Your bones shiver as you hear someone's death cry."
                },
                Lines(context));
            Assert.All(context.Messages, message => Assert.Same(victim, message.Victim));
        }
    }

    [Fact]
    public void DeathCry_OfSomeoneWhoKilledThemselves_IsNotHeardByThem()
    {
        var context = Died(Hit(_victim, _victim, 10));

        new DeathCry().Apply(context);

        Assert.Equal(
            new[]
            {
                "O:Your blood freezes as you hear $N's death cry.",
                "N:Your bones shiver as you hear someone's death cry."
            },
            Lines(context));
    }

    [Fact]
    public void PlayerDeath_LeavesACorpse_TakesThePenalty_AndTakesThemOutOfTheGame()
    {
        _victim.HitPoints = -20;
        _victim.Position = Position.Dead;
        (_victim.Mana, _victim.Movement) = (60, 30);
        _victim.AddAffect(TestAffects.Armor(hours: 5));
        _victim.AddAffect(TestAffects.Bless(hours: 5));
        var context = Died(Hit(_player, _victim, 10));

        // As they will come back, when they leave: nobody may change them after that
        var wayOut = new RecordingWayOut();
        new PlayerDeath(_experience, _world, wayOut).Apply(context);

        Assert.Contains(_world.GetObjectsInRoom(Room), obj => obj.Definition.Name.Contains("corpse"));
        Assert.Equal((Temple, 1, 60, 30, Position.Standing, 0, 5000 - 3333), Assert.Single(wayOut.Left));
        Assert.Equal(new[] { "V:You lose 3333 experience points." }, Lines(context));
    }

    [Fact]
    public void PlayerDeath_IsOnlyForPlayers()
    {
        var wayOut = new RecordingWayOut();
        new PlayerDeath(_experience, _world, wayOut).Apply(Died(Hit(_player, _mob, 10)));

        Assert.Empty(_world.GetObjectsInRoom(Room));
        Assert.Empty(wayOut.Left);
    }

    [Fact]
    public void MobDeath_LeavesACorpse_AndRemovesTheMob()
    {
        new MobDeath(_world).Apply(Died(Hit(_player, _mob, 10)));

        Assert.DoesNotContain(_mob, _world.Population.MobsIn(Room));
        Assert.Contains(_world.GetObjectsInRoom(Room), obj => obj.Definition.Name.Contains("corpse"));
    }

    [Fact]
    public void MobDeath_LeavesTheCorpseWhereTheMobWas_WhoeverKilledIt()
    {
        var killer = new MobInstance(2, _mob.Definition); // in no room at all

        new MobDeath(_world).Apply(Died(Hit(killer, _mob, 10)));

        Assert.DoesNotContain(_mob, _world.Population.MobsIn(Room));
        Assert.Contains(_world.GetObjectsInRoom(Room), obj => obj.Definition.Name.Contains("corpse"));
    }

    private EffectiveStats Stats => new(_rules);

    private static DamageContext Hit(ICombatant attacker, ICombatant victim, int damage) =>
        new(attacker, victim, damage);

    private static DamageContext Died(DamageContext context)
    {
        context.VictimDied = true;
        return context;
    }

    private Wimpy Wimpy() =>
        new(new FleeCommand(_world, _experience));

    private Kill Kill(ICombatListener listener) => new(_calculator, _experience, new[] { listener });

    private static IEnumerable<string> Lines(DamageContext context) =>
        context.Messages.Select(message => $"{message.Target.ToString()[0]}:{message.Template}");

    /// <summary>What everyone who left was like at that moment.</summary>
    private sealed class RecordingWayOut : IWayOut
    {
        public List<(int Room, int HitPoints, int Mana, int Movement, Position Position, int Affects, int Experience)>
            Left { get; } = new();

        public void LeaveDead(PlayerState player) => Left.Add((
            player.RoomId, player.HitPoints, player.Mana, player.Movement, player.Position, player.Affects.Count,
            player.Experience));
    }

    private sealed class RecordingListener : ICombatListener
    {
        public List<(ICombatant, ICombatant)> Hurts { get; } = new();
        public List<(ICombatant, ICombatant)> Kills { get; } = new();

        public void Hurt(ICombatant attacker, ICombatant victim) => Hurts.Add((attacker, victim));

        public void Killed(ICombatant killer, ICombatant victim) => Kills.Add((killer, victim));
    }
}

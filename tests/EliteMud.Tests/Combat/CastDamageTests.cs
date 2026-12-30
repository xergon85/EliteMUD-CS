using EliteMud.Application.Characters;
using EliteMud.Application.Combat;
using EliteMud.Application.Combat.DamageSteps;
using EliteMud.Application.Commands;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Effects;
using EliteMud.Application.Progression;
using EliteMud.Application.Skills;
using EliteMud.Application.Spells;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Server;
using EliteMud.Server.Adapters.Commands.Look;
using EliteMud.Server.Adapters.Commands.Shared;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;
using Microsoft.Extensions.Logging.Abstractions;

namespace EliteMud.Tests.Combat;

/// <summary>
/// What a damage spell does when it hits and kills (#42), as each player in the room sees it. Every die
/// shows 1, so magic missile does 24 at level 10.
/// </summary>
public sealed class CastDamageTests : IDisposable
{
    private const int Room = 3002; // not the temple, where the dead come back
    private const int Temple = CharacterStart.StartRoom;
    private const string Improved = "has improved";

    // The others in the room are warriors: they hear the magic words, not the spell
    private const string Words = "Caster mumbles the formula, 'waouq wuggurz'";

    private static readonly string Content = Path.Combine(RealWorld.RepositoryRoot, "content");

    private readonly MobInstance _mob;
    private readonly WorldState _world;
    private readonly TestConnection _caster;
    private readonly TestConnection _victim;
    private readonly TestConnection _observer;
    private readonly CommandRunner _cast;
    private readonly CombatCalculator _calculator;

    public CastDamageTests()
    {
        var rules = RulesContentLoader.Load(Content).Rules;
        var dice = new FixedRandom(1);
        var formulas = new FormulaEvaluator(dice);
        var spellMetadata = new SpellMetadataRegistry(ContentLoader.LoadSpells(Content));
        // Dodge and parry always activate here, so a test can tell whether a hit goes through them
        var skills = ContentLoader.LoadSkills(Content).ToDictionary(pair => pair.Key, pair => pair.Value);
        foreach (var type in new[] { new SkillId(318), new SkillId(328) })
        {
            var skill = skills[type];
            skills[type] = skill with
            {
                Mechanics = new SkillMechanics
                {
                    ActivationFormula = "return true",
                    EffectFormula = skill.Mechanics?.EffectFormula
                }
            };
        }

        var skillMetadata = new SkillMetadataRegistry(skills);
        _calculator = new CombatCalculator(new DodgeSkill(skillMetadata, formulas), new ParrySkill(skillMetadata, formulas));
        var experience = new ExperienceService(rules, formulas, new Random(1));

        // Alignment -1000 moves a neutral killer 62 towards good; 400 XP gives a 100 kill share
        var mobDefinition = new MobDefinition(
            100, "rat", "a rat", "A rat is here.", "Desc", 5, "Animal", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 1, -1000, new List<MobAttack>(), null,
            Experience: 400);
        _mob = new MobInstance(1, mobDefinition);

        _world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition>
            {
                [Temple] = new(Temple, "Temple", "Desc", new List<ExitDefinition>()),
                [Room] = new(Room, "Arena", "Desc", new List<ExitDefinition>(), RoomFlags.PkOk)
            }),
            new Dictionary<int, MobDefinition> { [100] = mobDefinition },
            new Dictionary<int, ObjectDefinition>(),
            new Dictionary<int, List<MobInstance>> { [Temple] = new(), [Room] = new() { _mob } },
            new Dictionary<int, List<ObjectInstance>> { [Temple] = new(), [Room] = new() },
            new List<ZoneDefinition>());

        var caster = new PlayerState(1, "Caster", Room, level: 10, "magic-user", "human", sex: Sex.Male)
        {
            Mana = 100,
            Position = Position.Standing
        };
        caster.SetSpell(new SpellId(32), 90);

        _caster = new TestConnection(1, caster);
        _victim = new TestConnection(2, new PlayerState(2, "Victim", Room, level: 5, "warrior", "human", sex: Sex.Male)
        {
            HitPoints = 100,
            MaxHitPoints = 100,
            Experience = 5000,
            Position = Position.Standing
        });
        _observer = new TestConnection(3, new PlayerState(3, "Observer", Room, level: 5, "warrior", "human", sex: Sex.Male));

        var connections = new ConnectionRegistry();
        connections.Add(_caster.Context);
        connections.Add(_victim.Context);
        connections.Add(_observer.Context);
        foreach (var connection in connections.GetConnections())
        {
            _world.Population.Enter(connection.Player, connection.Player.RoomId);
        }
        var progression = new PlayerProgression(experience, rules, NullLogger<PlayerProgression>.Instance);
        var stats = new EffectiveStats(rules, new FixedRandom(100)); // nobody resists or saves

        var damage = new CombatDamage(
            _calculator,
            new CombatExperience(progression, experience, NullLogger<CombatExperience>.Instance),
            _world,
            Array.Empty<ICombatListener>(),
            new FleeCommand(_world, new CombatExperience(progression, experience, NullLogger<CombatExperience>.Instance)),
            stats,
            new WorldOnlyWayOut(_world),
            NullLogger<IgnoreCorpse>.Instance);

        _cast = new CommandRunner(
            new CastCommand(
                new SpellRegistry(
                    spellMetadata, GameEffects.Catalog(formulas, stats, () => damage)),
                new TargetFinder(_world, new Visible(_world, Sight.Standard)),
                new AttackStarter(AttackRules.Standard(_world), Sight.Standard),
                new SpellCasting(
                    _world,
                    new MagicWords(TestActMessenger.For(_world, connections, dice), _world, dice),
                    dice)),
            TestActMessenger.For(_world, connections),
            new SessionCharacterOutput(connections),
            connections,
            new LookCommandHandler(
                _world, new Things(_world), new MockScriptEngine(), RulesContent.Empty, new SessionCharacterOutput(connections),
                TestActMessenger.For(_world, connections)));
    }

    public void Dispose()
    {
        _caster.Dispose();
        _victim.Dispose();
        _observer.Dispose();
    }

    private PlayerState Caster => _caster.Context.Player;
    private PlayerState Victim => _victim.Context.Player;

    [Fact]
    public async Task KillingAMob_EndsTheFight_MovesAlignment_LeavesACorpse_GivesKillExperience()
    {
        await Cast("'magic missile' rat");

        Assert.Equal(Position.Dead, _mob.Position);
        Assert.DoesNotContain(_mob, _world.Population.MobsIn(Room));
        Assert.Contains(_world.GetObjectsInRoom(Room), obj => obj.Definition.Name.Contains("corpse"));
        Assert.Null(Caster.Fighting);
        Assert.Equal(62, Caster.Alignment);
        Assert.Equal(
            new[]
            {
                "Your magic missile hits a rat! [24]",
                "A rat is dead!  R.I.P.",
                "You receive 100 experience points.",
                "Your blood freezes as you hear a rat's death cry."
            },
            CasterLines());
        Assert.Equal(
            new[]
            {
                Words,
                "Caster casts magic missile at a rat! [24]",
                "A rat is dead!  R.I.P.",
                "Your blood freezes as you hear a rat's death cry."
            },
            _observer.Lines());
    }

    [Fact]
    public async Task HittingAPlayer_StartsTheFight()
    {
        await Cast("'magic missile' victim");

        Assert.Equal(76, Victim.HitPoints);
        Assert.Same(Victim, Caster.Fighting);
        Assert.Same(Caster, Victim.Fighting);
        Assert.Equal(new[] { "Your magic missile hits Victim! [24]" }, CasterLines());
        Assert.Equal(
            new[] { Words, "Caster casts magic missile at you! [24]", "That Really did HURT!" }, _victim.Lines());
        Assert.Equal(new[] { Words, "Caster casts magic missile at Victim! [24]" }, _observer.Lines());
    }

    /// <summary>
    /// Legacy has dodge and parry in the melee hit only (fight.c hit()), not in damage(): spells can't be avoided.
    /// </summary>
    [Fact]
    public async Task HittingAPlayer_CannotBeDodgedOrParried()
    {
        Victim.Level = 30;
        Victim.SetSkill(new SkillId(318), 100);
        Victim.SetSkill(new SkillId(328), 100);

        // The same victim dodges melee damage: the test setup really activates dodge
        var meleeVictim = new PlayerState(9, "Melee", Room, level: 30, "warrior", "human", sex: Sex.Male)
        {
            HitPoints = 100,
            Position = Position.Standing
        };
        meleeVictim.SetSkill(new SkillId(318), 100);
        Assert.True(_calculator.DefendAgainstMelee(meleeVictim, 6).Dodged);

        await Cast("'magic missile' victim");

        Assert.Equal(76, Victim.HitPoints);
        Assert.Equal(
            new[] { Words, "Caster casts magic missile at you! [24]", "That Really did HURT!" }, _victim.Lines());
    }

    /// <summary>
    /// The extra damage against a victim who isn't on their feet is part of the melee hit (fight.c hit()), not
    /// damage(). Only a victim already fighting can be hit sitting: one who isn't is set fighting (and on their
    /// feet) before the damage, in legacy set_fighting too.
    /// </summary>
    [Fact]
    public async Task HittingASleepingPlayerInAFight_DoesNoExtraDamage()
    {
        Victim.Fighting = _observer.Context.Player; // e.g. put to sleep while fighting the observer
        Victim.Position = Position.Sleeping;
        Assert.Equal(12, _calculator.CalculateDamageWithPositionMultiplier(6, Position.Sleeping)); // melee: x2

        await Cast("'magic missile' victim");

        Assert.Equal(76, Victim.HitPoints);
        Assert.Equal(new[] { "Caster casts magic missile at you! [24]", "That Really did HURT!" }, _victim.Lines());
    }

    /// <summary>
    /// Legacy update_pos (fight.c): below 0 hp a player is stunned, incapacitated or mortally wounded; dead only
    /// below -10. The old cast path made every player at 0 hp or below dead. Legacy damage() tells the victim and
    /// the room how they are (fight.c:953–979).
    /// </summary>
    [Theory]
    [InlineData(24, 0, Position.Stunned,
        "Victim is stunned, but will probably regain consciousness again.",
        "You're stunned, but will probably regain consciousness again.")]
    [InlineData(21, -3, Position.Incapacitated,
        "Victim is incapacitated and will slowly die, if not aided.",
        "You are incapacitated and will slowly die, if not aided.")]
    [InlineData(18, -6, Position.MortallyWounded,
        "Victim is mortally wounded, and will die soon, if not aided.",
        "You are mortally wounded, and will die soon, if not aided.")]
    public async Task HittingAPlayerToZeroOrBelow_FollowsLegacyPositions(
        int hitPoints, int left, Position position, string toRoom, string toVictim)
    {
        Victim.HitPoints = (short)hitPoints;

        await Cast("'magic missile' victim");

        Assert.Equal(left, Victim.HitPoints);
        Assert.Equal(position, Victim.Position);
        Assert.Equal(new[] { "Your magic missile hits Victim! [24]", toRoom }, CasterLines());
        Assert.Equal(new[] { Words, "Caster casts magic missile at you! [24]", toVictim }, _victim.Lines());
        Assert.Equal(new[] { Words, "Caster casts magic missile at Victim! [24]", toRoom }, _observer.Lines());
    }

    /// <summary>
    /// A heavy hit and low hit points each get their line (legacy checks them separately; the combat tick used to
    /// send only one of them).
    /// </summary>
    [Fact]
    public async Task AHeavyHitThatLeavesThemLow_HurtsAndBleeds()
    {
        Victim.MaxHitPoints = 100;
        Victim.HitPoints = 28; // 24 is more than a fifth of 100, and leaves 4, less than a fifth

        await Cast("'magic missile' victim");

        Assert.Equal(
            new[]
            {
                Words,
                "Caster casts magic missile at you! [24]",
                "That Really did HURT!",
                "You wish that your wounds would stop BLEEDING so much!"
            },
            _victim.Lines());
    }

    /// <summary>
    /// A player killed by a spell (#40): kill experience for the caster, then legacy die(): a corpse where they
    /// fell, the death penalty, and out of the game, to come back in the temple with 1 hit point.
    /// </summary>
    [Fact]
    public async Task KillingAPlayer_LeavesACorpse_AndTakesThemOutOfTheGame()
    {
        Caster.Level = 30; // 34 damage: 3 hp - 34 is below -10, dead rather than incapacitated
        Victim.HitPoints = 3;

        await Cast("'magic missile' victim");

        Assert.Contains(_world.GetObjectsInRoom(Room), obj => obj.Definition.Name.Contains("corpse"));
        Assert.DoesNotContain(Victim, _world.Population.Players);
        Assert.Equal((Temple, 1, Position.Standing), (Victim.RoomId, Victim.HitPoints, Victim.Position));
        Assert.Equal(5000 - 3333, Victim.Experience);
        Assert.Equal(
            new[]
            {
                "Your magic missile hits Victim! [34]",
                "Victim is dead!  R.I.P.",
                "You receive 1250 experience points.",
                "Your blood freezes as you hear Victim's death cry."
            },
            CasterLines());
        Assert.Equal(
            new[]
            {
                Words,
                "Caster casts magic missile at you! [34]",
                "You are dead!  Sorry...",
                "You lose 3333 experience points."
            },
            _victim.Lines());
        Assert.Equal(
            new[]
            {
                Words,
                "Caster casts magic missile at Victim! [34]",
                "Victim is dead!  R.I.P.",
                "Your blood freezes as you hear Victim's death cry."
            },
            _observer.Lines());
    }

    private async Task Cast(string argument) =>
        await _cast.HandleAsync(new CommandRequest("cast", argument, null), _caster.Context, CancellationToken.None);

    /// <summary>The caster's lines, without proficiency improvement (random).</summary>
    private List<string> CasterLines() => _caster.Lines().Where(line => !line.Contains(Improved)).ToList();
}

using System.Text.Json;
using EliteMud.Application.Ai;
using EliteMud.Application.Combat;
using EliteMud.Application.Combat.DamageSteps;
using EliteMud.Application.Commands;
using EliteMud.Application.Effects;
using EliteMud.Application.Progression;
using EliteMud.Application.Skills;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Server;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;
using Microsoft.Extensions.Logging.Abstractions;

namespace EliteMud.Tests.Combat;

/// <summary>
/// What each damage source does when it hits and kills (#42): messages and their order, experience, alignment,
/// corpse. Every source should end the same way, as legacy damage() does for all of them.
/// </summary>
public class DamagePathTests
{
    private const int Room = 3002; // not the temple, where the dead come back
    private const int Temple = CharacterStart.StartRoom;
    private const string Improved = "just improved";

    private static readonly string Content = Path.Combine(RealWorld.RepositoryRoot, "content");

    [Fact]
    public void KickKillingAMob_EndsTheFight_MovesAlignment_LeavesACorpse_GivesKillExperience()
    {
        var fixture = new Fixture();

        var result = fixture.Kick(fixture.Attacker, fixture.Mob);

        fixture.AssertMobKilled();
        Assert.Equal(
            new[]
            {
                "A:Your kick at $N's kidneys made $M die. [50]",
                "V:$n kills you by kicking your kidneys in! [50]",
                "O:$N dies from $n's last kick in $S kidneys!",
                "A:$N is dead!  R.I.P.",
                "O:$N is dead!  R.I.P.",
                "A:You receive 100 experience points.",
                "A:Your blood freezes as you hear $N's death cry.",
                "O:Your blood freezes as you hear $N's death cry.",
                "N:Your bones shiver as you hear someone's death cry."
            },
            Lines(result));
    }

    [Fact]
    public void BashKillingAMob_EndsTheFight_MovesAlignment_LeavesACorpse_GivesKillExperience()
    {
        var fixture = new Fixture();
        fixture.Attacker.Equip(Shield(), EquipmentSlot.Shield);

        var result = fixture.Bash(fixture.Attacker, fixture.Mob);

        fixture.AssertMobKilled();
        Assert.Equal(
            new[]
            {
                "A:You easily bash $N.",
                "A:$N doesn't recover from your bash! -- $E is dead. [50]",
                "V:As $n bashes at you, you give up living and die... [50]",
                "O:$n easily bashes $N.",
                "O:$N dies after $n has bashed $M!",
                "A:$N is dead!  R.I.P.",
                "O:$N is dead!  R.I.P.",
                "A:You receive 100 experience points.",
                "A:Your blood freezes as you hear $N's death cry.",
                "O:Your blood freezes as you hear $N's death cry.",
                "N:Your bones shiver as you hear someone's death cry."
            },
            Lines(result));
    }

    /// <summary>Someone the bash kills comes back standing, and not on the ground.</summary>
    [Fact]
    public void BashKillingAPlayer_TakesThemOutOfTheGame_Standing()
    {
        var fixture = new Fixture();
        fixture.Attacker.Equip(Shield(), EquipmentSlot.Shield);
        var victim = fixture.VictimPlayer;

        fixture.Bash(fixture.Attacker, victim);

        Assert.DoesNotContain(victim, fixture.World.Population.Players);
        Assert.Equal((Temple, 1, Position.Standing), (victim.RoomId, victim.HitPoints, victim.Position));
    }

    /// <summary>The attack itself asks for a shield, so no attacker gets around it, typed command or not.</summary>
    [Fact]
    public void BashWithoutAShield_IsRefused_ForAPlayerAndAMobAlike()
    {
        var fixture = new Fixture();

        foreach (var (attacker, victim) in new (ICombatant, ICombatant)[]
                 {
                     (fixture.Attacker, fixture.Mob), (fixture.Mob, fixture.Attacker)
                 })
        {
            var result = fixture.Bash(attacker, victim);

            Assert.False(result.Success);
            Assert.Equal(new[] { "A:You need to have a shield, to bash something." }, Lines(result));
            Assert.Null(victim.Fighting);
        }
    }

    [Fact]
    public void BashByAMobWithAShield_IsTheSameAttack()
    {
        var fixture = new Fixture(skillsHit: false);
        fixture.Mob.Equip(Shield(), EquipmentSlot.Shield);

        var result = fixture.Bash(fixture.Mob, fixture.Attacker);

        Assert.Contains("V:$n tries to bash you but fails.", Lines(result));
        Assert.Equal(Position.Sitting, fixture.Mob.Position);
        Assert.Same(fixture.Mob, fixture.Attacker.Fighting);
    }

    /// <summary>Also the attack's own check: you can't reach someone who isn't in the room.</summary>
    [Fact]
    public void BashOnSomeoneWhoIsGone_IsRefused()
    {
        var fixture = new Fixture();
        fixture.Attacker.Equip(Shield(), EquipmentSlot.Shield);
        fixture.World.Population.Leave(fixture.Mob);

        var result = fixture.Bash(fixture.Attacker, fixture.Mob);

        Assert.Equal(new[] { "A:They aren't here." }, Lines(result));
        Assert.Null(fixture.Attacker.Fighting);
    }

    [Fact]
    public void BackstabKillingASleepingMob_EndsTheFight_MovesAlignment_LeavesACorpse_GivesKillExperience()
    {
        var fixture = new Fixture();
        fixture.Attacker.Equip(Dagger(), EquipmentSlot.Wield);
        fixture.Mob.Position = Position.Sleeping; // a sleeping victim is always hit

        var result = fixture.Backstab(fixture.Attacker, fixture.Mob);

        fixture.AssertMobKilled();
        var lines = Lines(result);
        Assert.StartsWith("A:you backstab $N! [", lines[0]);
        Assert.Equal(
            new[]
            {
                "A:$N is dead!  R.I.P.",
                "O:$N is dead!  R.I.P.",
                "A:You receive 100 experience points.",
                "A:Your blood freezes as you hear $N's death cry.",
                "O:Your blood freezes as you hear $N's death cry.",
                "N:Your bones shiver as you hear someone's death cry."
            },
            lines[^6..]);
    }

    /// <summary>
    /// Backstab multiplies the melee roll, which already counts the victim's position (legacy hit(): x2 against a
    /// sleeping victim, then the backstab multiplier, x2 at level 10).
    /// </summary>
    [Fact]
    public void BackstabbingASleepingMob_DoublesTheRollBeforeItsMultiplier()
    {
        var fixture = new Fixture(new FixedRandom(1));
        fixture.Attacker.Equip(Dagger(), EquipmentSlot.Wield);
        fixture.Mob.Position = Position.Sleeping;
        var roll = StrengthApply.ToDamage(fixture.Attacker.Strength) + fixture.Attacker.Damroll;

        var result = fixture.Backstab(fixture.Attacker, fixture.Mob);

        Assert.Equal($"A:you backstab $N! [{roll * 2 * 2}]", Lines(result)[0]);
    }

    /// <summary>
    /// A player killed by a skill (#40): kill experience for the killer, then legacy die(): a corpse where they
    /// fell, the death penalty, and out of the game, to come back in the temple with 1 hit point.
    /// </summary>
    [Fact]
    public void KickKillingAPlayer_LeavesACorpse_AndTakesThemOutOfTheGame()
    {
        var fixture = new Fixture();
        var victim = fixture.VictimPlayer;
        var killerExperience = fixture.Attacker.Experience;

        var result = fixture.Kick(fixture.Attacker, fixture.VictimPlayer);

        Assert.Contains(fixture.World.GetObjectsInRoom(Room), obj => obj.Definition.Name.Contains("corpse"));
        Assert.DoesNotContain(victim, fixture.World.Population.Players);
        Assert.Equal((Temple, 1, Position.Standing), (victim.RoomId, victim.HitPoints, victim.Position));
        Assert.Equal(5000 - 3333, victim.Experience);
        Assert.True(fixture.Attacker.Experience >= killerExperience + 1250);
        Assert.Null(fixture.Attacker.Fighting);
        Assert.Null(victim.Fighting);
        Assert.Equal(
            new[]
            {
                "A:Your kick at $N's kidneys made $M die. [50]",
                "V:$n kills you by kicking your kidneys in! [50]",
                "O:$N dies from $n's last kick in $S kidneys!",
                "A:$N is dead!  R.I.P.",
                "O:$N is dead!  R.I.P.",
                "V:You are dead!  Sorry...",
                "A:You receive 1250 experience points.",
                "A:Your blood freezes as you hear $N's death cry.",
                "O:Your blood freezes as you hear $N's death cry.",
                "N:Your bones shiver as you hear someone's death cry.",
                "V:You lose 3333 experience points."
            },
            Lines(result));
    }

    /// <summary>
    /// Legacy damage() gives kill experience and moves alignment only when ch != victim (fight.c:1034). A player
    /// who kills themselves still dies (corpse, penalty, out of the game), with no reward and no killer's line.
    /// </summary>
    [Fact]
    public void KillingYourself_DiesWithoutAKillReward()
    {
        var fixture = new Fixture();
        var player = fixture.Attacker;
        player.HitPoints = 5;
        player.Experience = 100_000;

        var outcome = fixture.Damage().HurtSelf(player, 50);

        Assert.True(outcome.VictimDied);
        Assert.Equal(Temple, player.RoomId);
        Assert.Contains(fixture.World.GetObjectsInRoom(Room), obj => obj.Definition.Name.Contains("corpse"));
        Assert.True(player.Experience < 100_000); // the penalty, and no kill share
        Assert.Equal(0, player.Alignment);
        var lines = outcome.Messages.Select(message => $"{message.Target.ToString()[0]}:{message.Template}").ToList();
        Assert.Equal("O:$N is dead!  R.I.P.", lines[0]);
        Assert.Equal("V:You are dead!  Sorry...", lines[1]);
        Assert.Equal("O:Your blood freezes as you hear $N's death cry.", lines[2]);
        Assert.Equal("N:Your bones shiver as you hear someone's death cry.", lines[3]);
        Assert.StartsWith("V:You lose ", lines[4]);
        Assert.DoesNotContain(player, fixture.World.Population.Players);
    }

    /// <summary>
    /// A mob killer (the combat tick): it takes a quarter of the victim's experience before the death penalty, and
    /// the player dies as to any other killer. What the killer reads goes to the mob, where nobody reads it.
    /// </summary>
    [Fact]
    public void AMobKillingAPlayer_TakesItsShare_LeavesACorpse_AndTakesThemOutOfTheGame()
    {
        var fixture = new Fixture();
        var mob = fixture.Mob;
        var victim = fixture.VictimPlayer;

        var outcome = fixture.Hit(mob, victim, 50);

        Assert.True(outcome.VictimDied);
        Assert.Contains(fixture.World.GetObjectsInRoom(Room), obj => obj.Definition.Name.Contains("corpse"));
        Assert.DoesNotContain(victim, fixture.World.Population.Players);
        Assert.Equal((Temple, 1), (victim.RoomId, victim.HitPoints));
        Assert.Equal(5000 - 3333, victim.Experience);
        Assert.True(mob.Experience > 400 + 125); // damage experience (5 × 50 / 2), then a kill share capped by level
        Assert.Null(mob.Fighting);
        Assert.Null(victim.Fighting);
        Assert.Equal(
            new[]
            {
                "A:$N is dead!  R.I.P.",
                "O:$N is dead!  R.I.P.",
                "V:You are dead!  Sorry...",
                "A:Your blood freezes as you hear $N's death cry.",
                "O:Your blood freezes as you hear $N's death cry.",
                "N:Your bones shiver as you hear someone's death cry.",
                "V:You lose 3333 experience points."
            },
            outcome.Messages.Select(message => $"{message.Target.ToString()[0]}:{message.Template}"));
    }

    /// <summary>kill rolls to hit a mob too (#48); fixed dice of 20 roll a natural 20, which always hits.</summary>
    [Fact]
    public void KillFirstHitKillingAMob_EndsTheFight_MovesAlignment_LeavesACorpse_GivesKillExperience()
    {
        var fixture = new Fixture(new FixedRandom(20));

        var result = fixture.Kill(fixture.Attacker, fixture.Mob);

        fixture.AssertMobKilled();
        Assert.Equal(
            new[]
            {
                "A:$N is dead!  R.I.P.",
                "O:$N is dead!  R.I.P.",
                "A:You receive 100 experience points.",
                "A:Your blood freezes as you hear $N's death cry.",
                "O:Your blood freezes as you hear $N's death cry.",
                "N:Your bones shiver as you hear someone's death cry."
            },
            Lines(result)[^6..]);
    }

    /// <summary>
    /// kill on a player: the resolved hit goes through the same death as every other source (#40). Fixed dice of
    /// 20 make the roll a natural 20, which always hits.
    /// </summary>
    [Fact]
    public void KillFirstHitKillingAPlayer_LeavesACorpse_AndTakesThemOutOfTheGame()
    {
        var fixture = new Fixture(new FixedRandom(20));
        var victim = fixture.VictimPlayer;
        fixture.Attacker.Movement = 100;
        var killerExperience = fixture.Attacker.Experience;

        var result = fixture.Kill(fixture.Attacker, fixture.VictimPlayer);

        Assert.Contains(fixture.World.GetObjectsInRoom(Room), obj => obj.Definition.Name.Contains("corpse"));
        Assert.DoesNotContain(victim, fixture.World.Population.Players);
        Assert.Equal((Temple, 1, Position.Standing), (victim.RoomId, victim.HitPoints, victim.Position));
        Assert.Equal(5000 - 3333, victim.Experience);
        Assert.True(fixture.Attacker.Experience >= killerExperience + 1250);
        Assert.Null(fixture.Attacker.Fighting);
        Assert.Null(victim.Fighting);

        var lines = Lines(result);
        Assert.Equal(3 + 8, lines.Count); // the blow as each of them reads it, and nothing before it
        Assert.Equal(
            new[]
            {
                "A:$N is dead!  R.I.P.",
                "O:$N is dead!  R.I.P.",
                "V:You are dead!  Sorry...",
                "A:You receive 1250 experience points.",
                "A:Your blood freezes as you hear $N's death cry.",
                "O:Your blood freezes as you hear $N's death cry.",
                "N:Your bones shiver as you hear someone's death cry.",
                "V:You lose 3333 experience points."
            },
            lines[^8..]);
    }

    /// <summary>Out of movement, kill doesn't attack at all, so no fight starts (legacy hit(), fight.c:1162).</summary>
    [Fact]
    public void KillWhenOutOfMovement_StartsNoFight()
    {
        var fixture = new Fixture(new FixedRandom(2)); // not the 1 in 4 that pants
        fixture.Attacker.Movement = 0;

        var result = fixture.Kill(fixture.Attacker, fixture.Mob);

        Assert.Empty(result.Messages);
        Assert.Null(fixture.Attacker.Fighting);
        Assert.Null(fixture.Mob.Fighting);
        Assert.Equal(10, fixture.Mob.HitPoints);
    }

    /// <summary>kill can miss a mob now (#48): no damage, the "misses" lines, and the fight still starts.</summary>
    [Fact]
    public void KillMissingAMob_StartsTheFightWithoutDamage()
    {
        var fixture = new Fixture(new FixedRandom(1)); // a natural 1 misses anyone awake

        var result = fixture.Kill(fixture.Attacker, fixture.Mob);

        Assert.Equal(10, fixture.Mob.HitPoints);
        Assert.Same(fixture.Mob, fixture.Attacker.Fighting);
        Assert.Same(fixture.Attacker, fixture.Mob.Fighting);
        Assert.Equal(
            new[] { "A:You miss $N by miles with your hit.", "O:$n clumsily misses $N with $s hit." },
            Lines(result).Where(line => !line.StartsWith("V:"))); // nobody reads what the mob is told
    }

    /// <summary>
    /// A miss still goes through damage(), so a victim below their wimpy level tries to flee, and the skill's result
    /// carries those lines after its own miss lines.
    /// </summary>
    [Fact]
    public void KickMissingAPlayerBelowTheirWimpy_StillShowsTheirAttemptToFlee()
    {
        var fixture = new Fixture(skillsHit: false);
        fixture.VictimPlayer.WimpyLevel = 20;
        fixture.VictimPlayer.HitPoints = 10;

        var result = fixture.Kick(fixture.Attacker, fixture.VictimPlayer);

        Assert.Equal(
            new[]
            {
                "A:Your beautiful full-circle kick misses $N by a mile.",
                "V:$n makes a nice ballet step which plants a foot a mile above your head.",
                "O:$n makes a nice ballet step which plants a foot a mile above $N's head.",
                "V:You wimp out, and attempt to flee!",
                "V:PANIC!  You couldn't escape!" // the arena has no exits
            },
            Lines(result));
    }

    /// <summary>A MOB_MEMORY mob remembers whoever hurts it, whatever the source (legacy damage()).</summary>
    [Fact]
    public void AMemoryMob_RemembersWhoKicksIt()
    {
        var fixture = new Fixture();
        var definition = fixture.Mob.Definition with { ParsedFlags = MobFlags.Memory };
        var mob = new MobInstance(2, definition) { HitPoints = 1000 };
        fixture.World.Population.Enter(mob, Room);

        fixture.Kick(fixture.Attacker, mob);

        Assert.Contains(fixture.Attacker.Id, mob.Memory);
    }

    /// <summary>
    /// A player already dead (e.g. the combat tick is still handling their death) can't be damaged or die again:
    /// no second corpse, penalty or kill reward. Legacy damage(): "Attempt to damage a corpse" (fight.c:787).
    /// </summary>
    [Fact]
    public void DamagingAPlayerAlreadyDead_DoesNothing()
    {
        var fixture = new Fixture();
        var victim = fixture.VictimPlayer;
        victim.HitPoints = -15;
        victim.Position = Position.Dead;
        var killerExperience = fixture.Attacker.Experience;

        var outcome = fixture.Hit(fixture.Attacker, victim, 50);

        Assert.False(outcome.VictimDied);
        Assert.Equal(0, outcome.Damage);
        Assert.Empty(outcome.Messages);
        Assert.Equal(-15, victim.HitPoints);
        Assert.Equal(Room, victim.RoomId);
        Assert.Equal(5000, victim.Experience);
        Assert.Equal(killerExperience, fixture.Attacker.Experience);
        Assert.Null(fixture.Attacker.Fighting);
        Assert.DoesNotContain(fixture.World.GetObjectsInRoom(Room), obj => obj.Definition.Name.Contains("corpse"));
    }

    [Fact]
    public void AMiss_DoesNotKillAMobAlreadyAtZeroHitPoints()
    {
        var fixture = new Fixture();
        fixture.Mob.HitPoints = 0; // e.g. left behind by the first hit of kill
        var experience = fixture.Attacker.Experience;

        var outcome = fixture.Hit(fixture.Attacker, fixture.Mob, 0);

        Assert.False(outcome.VictimDied);
        Assert.Empty(outcome.Messages);
        Assert.Contains(fixture.Mob, fixture.World.Population.MobsIn(Room));
        Assert.Equal(experience, fixture.Attacker.Experience);
        Assert.Equal(0, fixture.Attacker.Alignment);
    }

    /// <summary>Messages as "A:"/"V:"/"O:"/"R:" + template, without skill-improvement lines (random).</summary>
    private static ObjectInstance Shield() => new(900, new ObjectDefinition(
        900, "shield", "a shield", "A shield is here.", "Desc", "Armor",
        new List<string> { "Take", "Shield" }, new List<string>(), null, new List<int>(), 1, 10,
        new List<IStatModifier>()));

    /// <summary>Without dice, so it adds nothing to the damage.</summary>
    private static ObjectInstance Dagger() => new(901, new ObjectDefinition(
        901, "dagger", "a dagger", "A dagger is here.", "Desc", "Weapon",
        new List<string> { "Take", "Wield" }, new List<string>(),
        new ObjectDetails { Weapon = new ObjectWeapon(0, 0, DamageType.Stab, 10) }, new List<int>(), 1, 10,
        new List<IStatModifier>()));

    private static List<string> Lines(SkillResult result) =>
        result.Messages
            .Where(message => !message.Template.Contains(Improved))
            .Select(message => $"{message.Target.ToString()[0]}:{message.Template}")
            .ToList();

    private sealed class Fixture
    {
        private readonly SkillRegistry _skills;
        private readonly CombatCalculator _calculator;
        private readonly CombatExperience _experience;
        private readonly PlayerProgression _progression;
        private readonly RulesContent _rules;

        /// <param name="combatRandom">Dice for melee hit and damage rolls (default: shared)</param>
        /// <param name="skillsHit">Whether kick, bash and backstab hit (default) or always miss</param>
        public Fixture(Random? combatRandom = null, bool skillsHit = true)
        {
            var rules = RulesContentLoader.Load(Content).Rules;
            _rules = rules;
            var formulas = new FormulaEvaluator(new Random(1));

            // Every skill hits for 50; these tests are about what happens after the hit, not the rolls
            var skills = ContentLoader.LoadSkills(Content).ToDictionary(pair => pair.Key, pair => pair.Value);
            var chance = skillsHit ? "return true" : "return false";
            foreach (var type in new[] { new SkillId(323), new SkillId(324) })
            {
                var use = skills[type].Use!;
                skills[type] = skills[type] with
                {
                    Use = use with { Chance = chance, OnHit = use.OnHit.Select(HurtsFor50).ToList() }
                };
            }

            var backstab = skills[new SkillId(315)];
            skills[backstab.Id] = backstab with
            {
                Mechanics = new SkillMechanics
                {
                    HitFormula = chance,
                    DamageFormula = "return 50",
                    DamageMultiplierFormula = backstab.Mechanics?.DamageMultiplierFormula,
                    Requirements = backstab.Mechanics?.Requirements
                }
            };

            var metadata = new SkillMetadataRegistry(skills);
            _skills = new SkillRegistry(metadata, formulas, GameEffects.Catalog(formulas, Stats, Damage));
            _calculator = new CombatCalculator(
                new DodgeSkill(metadata, formulas), new ParrySkill(metadata, formulas), combatRandom);
            var experienceService = new ExperienceService(rules, formulas, new Random(1));
            _progression = new PlayerProgression(experienceService, rules, NullLogger<PlayerProgression>.Instance);
            _experience = new CombatExperience(_progression, experienceService, NullLogger<CombatExperience>.Instance);

            // Alignment -1000 moves a neutral killer 62 towards good; 400 XP gives a 100 kill share
            var mobDefinition = new MobDefinition(
                100, "rat", "a rat", "A rat is here.", "Desc", 5, "Animal", "None",
                new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
                new List<string>(), 10, 10, -1000, new List<MobAttack>(), null,
                Experience: 400);
            Mob = new MobInstance(1, mobDefinition);

            World = new WorldState(
                new WorldDefinition(new Dictionary<int, RoomDefinition>
                {
                    [Temple] = new(Temple, "Temple", "Desc", new List<ExitDefinition>()),
                    [Room] = new(Room, "Arena", "Desc", new List<ExitDefinition>(), RoomFlags.PkOk)
                }),
                new Dictionary<int, MobDefinition> { [100] = mobDefinition },
                new Dictionary<int, ObjectDefinition>(),
                new Dictionary<int, List<MobInstance>> { [Temple] = new(), [Room] = new() { Mob } },
                new Dictionary<int, List<ObjectInstance>> { [Temple] = new(), [Room] = new() },
                new List<ZoneDefinition>());

            Attacker = new PlayerState(1, "Tester", Room, level: 10, "thief", "human", sex: Sex.Male)
            {
                Damroll = 50, // the first hit of kill does at least 50 too
                Position = Position.Standing
            };
            foreach (var type in new[] { new SkillId(323), new SkillId(324), new SkillId(315) })
            {
                Attacker.SetSkill(type, 100);
            }

            VictimPlayer = new PlayerState(2, "Victim", Room, level: 5, "warrior", "human", sex: Sex.Male)
            {
                HitPoints = 5,
                Experience = 5000,
                Position = Position.Standing
            };
            World.Population.Enter(Attacker, Room);
            World.Population.Enter(VictimPlayer, Room);
        }

        /// <summary>The effect with 50 for its amount, if it has one.</summary>
        private static SpellEffect HurtsFor50(SpellEffect effect) => effect with
        {
            Fields = effect.Fields
                .Select(field => field.Key == "amount"
                    ? KeyValuePair.Create(field.Key, JsonSerializer.SerializeToElement("return 50"))
                    : field)
                .ToList()
        };

        public WorldState World { get; }
        public EffectiveStats Stats => new(_rules);
        public MobInstance Mob { get; }
        public PlayerState Attacker { get; }
        public PlayerState VictimPlayer { get; }

        public CombatDamage Damage() => new(
            _calculator,
            _experience,
            World,
            new[] { new MobMemory() },
            new FleeCommand(World, _experience),
            Stats,
            new WorldOnlyWayOut(World),
            NullLogger<IgnoreCorpse>.Instance);

        public DamageOutcome Hit(ICombatant attacker, ICombatant victim, int damage)
        {
            var attempt = Attack.Start(attacker, victim, AttackRules.Standard(World));
            return Damage().Apply(Assert.IsType<AttackAttempt.Allowed>(attempt).Attack, damage);
        }

        public SkillResult Kick(ICombatant attacker, ICombatant victim) =>
            Run(attacker, victim, Made(new SkillId(323)).Use);

        public SkillResult Bash(ICombatant attacker, ICombatant victim) =>
            Run(attacker, victim, Made(new SkillId(324)).Use);

        /// <summary>A skill that is made by its file, told by the first of its sets of texts.</summary>
        private ContentSkillAttack Made(SkillId id) => new(
            _skills.ContentSkills.Single(skill => skill.SkillId == id), Damage(), World, new FixedRandom(1),
            NullLogger<ContentSkillAttack>.Instance);

        public SkillResult Backstab(ICombatant attacker, ICombatant victim) =>
            Run(attacker, victim,
                new BackstabSkillExecutor(_skills, new MeleeRoll(_calculator, Stats), Damage()).Execute);

        public SkillResult Kill(ICombatant attacker, ICombatant victim) =>
            Run(attacker, victim, attack => new TriggerOrBlow(
                _calculator,
                new AttackSkills([]),
                new MeleeHit(new MeleeRoll(_calculator, Stats), _calculator, Damage(), Stats),
                new FormulaEvaluator(new Random(1)),
                NullLogger<TriggerOrBlow>.Instance).Take(attack));

        private SkillResult Run(ICombatant attacker, ICombatant victim, Func<Attack, SkillResult> skill) =>
            Attack.Start(attacker, victim, AttackRules.Standard(World)) switch
            {
                AttackAttempt.Allowed(var attack) => skill(attack),
                AttackAttempt.Refused(var why) => SkillResult.Failed(why),
                var other => throw new InvalidOperationException($"Unknown attempt: {other}")
            };

        public void AssertMobKilled()
        {
            Assert.Equal(Position.Dead, Mob.Position);
            Assert.DoesNotContain(Mob, World.Population.MobsIn(Room));
            Assert.Contains(World.GetObjectsInRoom(Room), obj => obj.Definition.Name.Contains("corpse"));
            Assert.Null(Attacker.Fighting);
            Assert.Null(Mob.Fighting);
            Assert.Equal(62, Attacker.Alignment);
            Assert.True(Attacker.Experience > 100); // damage XP + the 100 kill share
        }
    }
}

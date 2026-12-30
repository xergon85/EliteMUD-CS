using EliteMud.Application.Characters;
using EliteMud.Application.Combat.DamageSteps;
using EliteMud.Application.Combat;
using EliteMud.Application.Commands;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Effects;
using EliteMud.Application.Progression;
using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Server;
using EliteMud.Tests.Combat;
using EliteMud.Tests.Server;
using Microsoft.Extensions.Logging.Abstractions;

namespace EliteMud.Tests.Progression;

/// <summary>
/// A kick that kills a mob goes through the shared kill-reward path: kill XP from the mob's experience, the
/// legacy messages after the death messages, and a level-up with a save request.
/// </summary>
public class KillExperienceIntegrationTests
{
    private static readonly string Content = Path.Combine(RealWorld.RepositoryRoot, "content");

    [Fact]
    public void KickingAMobToDeath_GivesKillExperienceAndLevelsUp()
    {
        var rules = RulesContentLoader.Load(Content).Rules;
        var formulas = new FormulaEvaluator(new Random(1));

        // Kick always hits here; this tests the reward, not the roll (random(1,101) can miss even at 100%)
        var skills = ContentLoader.LoadSkills(Content).ToDictionary(pair => pair.Key, pair => pair.Value);
        var kickId = new SkillId(323);
        var kick = skills[kickId];
        skills[kickId] = kick with
        {
            Use = kick.Use! with { Checks = [new WrittenCheck.SkillRoll("return true", "checks[0].chance")] }
        };
        var metadata = new SkillMetadataRegistry(skills);
        var calculator = new CombatCalculator(new DodgeSkill(metadata, formulas), new ParrySkill(metadata, formulas));

        var mobDefinition = new MobDefinition(
            100, "rat", "a rat", "A rat is here.", "Desc", 5, "Animal", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 1, 0, new List<MobAttack>(), null,
            Experience: 4000);
        var mob = new MobInstance(1, mobDefinition);
        var world = new WorldState(
            new WorldDefinition(new Dictionary<int, RoomDefinition> { [3001] = new(3001, "Temple", "Desc", new List<ExitDefinition>()) }),
            new Dictionary<int, MobDefinition> { [100] = mobDefinition },
            new Dictionary<int, ObjectDefinition>(),
            new Dictionary<int, List<MobInstance>> { [3001] = new() { mob } },
            new Dictionary<int, List<ObjectInstance>> { [3001] = new() },
            new List<ZoneDefinition>());

        var experience = new ExperienceService(rules, formulas, new Random(1));
        var progression = new PlayerProgression(experience, rules, NullLogger<PlayerProgression>.Instance);
        var combatExperience = new CombatExperience(progression, NullLogger<CombatExperience>.Instance);
        var damage = new CombatDamage(
            calculator,
            combatExperience,
            world,
            Array.Empty<ICombatListener>(),
            new FleeCommand(world, combatExperience),
            new EffectiveStats(rules),
            new WorldOnlyWayOut(world),
            NullLogger<IgnoreCorpse>.Instance);
        var registry = new SkillRegistry(
            metadata, formulas, GameEffects.Catalog(formulas, new EffectiveStats(rules), () => damage));
        var executor = new ContentSkillAttack(
            registry.ContentSkills.Single(skill => skill.SkillId == kickId), damage, world,
            new Things(world, Sight.Standard), new Random(1), NullLogger<ContentSkillAttack>.Instance);

        var player = new PlayerState(1, "Tester", 3001, level: 1, "warrior", "human", sex: Sex.Male)
        {
            Experience = 2600, // level 1 needs 2666; the capped kill share (266) crosses it
            Constitution = 16
        };
        player.SetSkill(new SkillId(323), 100);

        var attempt = Attack.Start(player, mob, AttackRules.Standard(world), Sight.Standard);
        var result = executor.Use(Assert.IsType<AttackAttempt.Allowed>(attempt).Attack);

        Assert.True(result.Success);
        Assert.Equal(Position.Dead, mob.Position);
        Assert.Equal(2, player.Level);
        Assert.Equal(0, player.Experience);
        Assert.True(player.SaveRequested);
        Assert.Equal("the #wHuman#N Swordpupil", player.Title);

        var actorLines = result.Messages.Where(m => m.Target == SkillMessageTarget.Actor).Select(m => m.Template).ToList();
        var dead = actorLines.IndexOf("$N is dead!  R.I.P.");
        Assert.True(dead >= 0);
        Assert.Matches("^You (rise|gain|advance) a level!$", actorLines[dead + 1]);
    }
}

using EliteMud.Application.Skills;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Tests.Ai;

namespace EliteMud.Tests.Skills;

/// <summary>
/// Tests for dodge passive skill and combat damage reduction.
/// Based on legacy EliteMUD fight.c:1543-1551
/// </summary>
public class DodgeSkillTests
{
    private readonly CombatCalculator _combatCalculator;

    public DodgeSkillTests()
    {
        // Create skill registry from JSON
        var registry = CreateSkillRegistry();
        
        // Create formula evaluator for Lua formulas
        var formulaEvaluator = new FormulaEvaluator();
        
        // Create CombatCalculator with dodge and parry skills for tests
        var dodgeSkill = new DodgeSkill(registry, formulaEvaluator);
        var parrySkill = new ParrySkill(registry, formulaEvaluator);
        _combatCalculator = new CombatCalculator(dodgeSkill, parrySkill);
    }

    [Theory]
    [InlineData(318, 0, "dodge")]
    [InlineData(327, 15, null)]
    [InlineData(328, 5, "parry")]
    [InlineData(338, 15, null)]
    public void Defense_UsesDodgeAndParryAtTheirLegacyNumbers(int id, int expectedDamage, string? action)
    {
        var registry = CreateSkillRegistry();
        var formulas = new FormulaEvaluator(new FixedRandom(1));
        var calculator = new CombatCalculator(new DodgeSkill(registry, formulas), new ParrySkill(registry, formulas));
        var player = CreatePlayer(level: 10);
        player.SetSkill(new SkillId(id), 100);
        player.Equip(
            new ObjectInstance(1, new ObjectDefinition(
                1, "shield", "a shield", "A shield is here.", "Desc", "Armor", ["Take", "Shield"], [], null, [], 1, 10, [])),
            EquipmentSlot.Shield); // parrying takes one

        var defense = calculator.DefendAgainstMelee(player, 15);

        Assert.Equal(expectedDamage, defense.Damage);
        Assert.Equal(action == "dodge", defense.Dodged);
        if (action is null)
        {
            Assert.Null(defense.Message);
        }
        else
        {
            Assert.Contains(action, defense.Message);
        }
        Assert.Equal(id == 327 ? 100 : 0, player.GetSkill(new SkillId(327)));
        Assert.Empty(player.GetAllSkillgainTimes());
    }

    /// <summary>Knowing the skill is enough, and a shield for a parry: the level isn't asked, as in legacy.</summary>
    [Theory]
    [InlineData(318, false, true)]
    [InlineData(328, true, true)]
    [InlineData(328, false, false)]
    public void Defense_IsForAnyLevel(int id, bool shield, bool defends)
    {
        var registry = CreateSkillRegistry();
        var formulas = new FormulaEvaluator(new FixedRandom(1));
        var calculator = new CombatCalculator(new DodgeSkill(registry, formulas), new ParrySkill(registry, formulas));
        var victim = CreatePlayer(level: 0);
        victim.SetSkill(new SkillId(id), 100);
        if (shield)
        {
            victim.Equip(
                new ObjectInstance(1, new ObjectDefinition(
                    1, "shield", "a shield", "A shield is here.", "Desc", "Armor", ["Take", "Shield"], [], null, [], 1, 10, [])),
                EquipmentSlot.Shield);
        }

        var defense = calculator.DefendAgainstMelee(victim, 15);

        Assert.Equal(defends, defense.Message is not null);
    }

    [Fact]
    public void DefendAgainstMelee_NoDodgeSkill_TakesFullDamage()
    {
        // Arrange
        var victim = CreatePlayer(level: 10);
        victim.SetSkill(new SkillId(318), 0); // No dodge skill

        // Act
        var result = _combatCalculator.DefendAgainstMelee(victim, 20);

        // Assert
        Assert.Equal(20, result.Damage);
        Assert.False(result.Dodged);
        Assert.Null(result.Message);
    }

    [Fact]
    public void DefendAgainstMelee_HighDodgeSkill_CanDodge()
    {
        // Arrange
        var victim = CreatePlayer(level: 10);
        victim.SetSkill(new SkillId(318), 100); // 100% dodge skill
        victim.HitPoints = 100;

        // Act - Try 100 times with low damage
        // Formula: random(1,250) + damage < skill
        // With damage=1 and skill=100, dodge should trigger frequently
        int dodgeCount = 0;
        
        for (int i = 0; i < 100; i++)
        {
            victim.HitPoints = 100; // Reset HP
            var result = _combatCalculator.DefendAgainstMelee(victim, 1);
            if (result.Dodged)
            {
                dodgeCount++;
            }
        }

        // Assert
        // With skill=100 and damage=1, check is: random(1,250)+1 < 100
        // Success when random roll is <=98, which is ~39% of the time
        // After 100 attempts, expect ~39 dodges (allow 20-60 range for randomness)
        Assert.True(dodgeCount > 20 && dodgeCount < 60, 
            $"Expected 20-60 dodges, got {dodgeCount}");
    }

    [Fact]
    public void DefendAgainstMelee_DodgeSucceeds_ReducesDamageByTwoTimesLevel()
    {
        // Arrange
        var victim = CreatePlayer(level: 10);
        victim.SetSkill(new SkillId(318), 100);
        victim.HitPoints = 100;

        // Act - Keep trying until dodge succeeds
        DamageResult? dodgeResult = null;
        for (int i = 0; i < 1000; i++)
        {
            victim.HitPoints = 100;
            var result = _combatCalculator.DefendAgainstMelee(victim, 50);
            if (result.Dodged)
            {
                dodgeResult = result;
                break;
            }
        }

        // Assert
        Assert.NotNull(dodgeResult);
        // Damage reduction = 2 * level = 2 * 10 = 20
        // Final damage = 50 - 20 = 30
        Assert.Equal(30, dodgeResult.Damage);
        Assert.Equal("You dodge the attack!", dodgeResult.Message);
    }

    [Fact]
    public void DefendAgainstMelee_DodgeSucceeds_ImprovesDodgeSkill()
    {
        // Arrange
        var victim = CreatePlayer(level: 10);
        victim.SetSkill(new SkillId(318), 50); // Start at 50%
        victim.HitPoints = 100;

        // Act - Keep trying until dodge succeeds AND improves
        int skillBefore = victim.GetSkill(new SkillId(318));
        bool skillImproved = false;
        
        for (int i = 0; i < 10000 && !skillImproved; i++)
        {
            victim.HitPoints = 100;
            var result = _combatCalculator.DefendAgainstMelee(victim, 10);
            
            if (result.Dodged && victim.GetSkill(new SkillId(318)) > skillBefore)
            {
                skillImproved = true;
            }
        }

        // Assert
        Assert.True(skillImproved);
        Assert.True(victim.GetSkill(new SkillId(318)) >= skillBefore);
    }

    [Fact]
    public void DefendAgainstMelee_HighDamage_HarderToDodge()
    {
        // Arrange
        var victim = CreatePlayer(level: 10);
        victim.SetSkill(new SkillId(318), 100);
        victim.HitPoints = 1000;

        // Act - Test with high damage (harder to dodge)
        // Formula: random(1,250) + damage < skill
        // With damage=200 and skill=100, dodge is impossible
        int dodgeCount = 0;
        
        for (int i = 0; i < 100; i++)
        {
            victim.HitPoints = 1000;
            var result = _combatCalculator.DefendAgainstMelee(victim, 200);
            if (result.Dodged)
            {
                dodgeCount++;
            }
        }

        // Assert - Should be 0 dodges (200 damage makes check impossible)
        Assert.Equal(0, dodgeCount);
    }

    [Fact]
    public void DefendAgainstMelee_CanReduceDamageToZero()
    {
        // Arrange
        var victim = CreatePlayer(level: 50); // High level
        victim.SetSkill(new SkillId(318), 100);
        victim.HitPoints = 100;

        // Act - Try with low damage that dodge can completely negate
        // Dodge reduces by 2*level = 2*50 = 100
        DamageResult? result = null;
        for (int i = 0; i < 1000; i++)
        {
            victim.HitPoints = 100;
            var r = _combatCalculator.DefendAgainstMelee(victim, 50);
            if (r.Dodged)
            {
                result = r;
                break;
            }
        }

        // Assert
        Assert.NotNull(result);
        // 50 damage - 100 reduction = -50, capped at 0
        Assert.Equal(0, result.Damage);
        Assert.True(result.Dodged);
    }

    [Fact]
    public void DefendAgainstMelee_DamageCapAt500()
    {
        // Arrange
        var victim = CreatePlayer(level: 1);
        victim.SetSkill(new SkillId(318), 0);
        victim.HitPoints = 1000;

        // Act - Try to apply 600 damage
        var result = _combatCalculator.DefendAgainstMelee(victim, 600);

        // Assert - Should cap at 500
        Assert.Equal(500, result.Damage);
    }

    private static PlayerState CreatePlayer(int level = 10)
    {
        return new PlayerState(
            id: 1,
            name: "TestPlayer",
            roomId: 1000,
            level: (byte)level,
            characterClass: "Warrior",
            race: "Human",
            sex: Sex.Male
        );
    }

    private static SkillMetadataRegistry CreateSkillRegistry()
    {
        var contentRoot = FindContentRoot();
        var skillsById = EliteMud.Server.ContentLoader.LoadSkills(contentRoot);
        return new SkillMetadataRegistry(skillsById);
    }

    private static string FindContentRoot()
    {
        var directory = new DirectoryInfo(Environment.CurrentDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "content");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not find content directory");
    }
}

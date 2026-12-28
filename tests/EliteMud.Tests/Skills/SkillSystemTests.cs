using EliteMud.Game;

namespace EliteMud.Tests.Skills;

/// <summary>
/// Tests for basic skill storage, retrieval, and improvement mechanics.
/// Based on legacy EliteMUD skills system research.
/// </summary>
public class SkillSystemTests
{
    [Fact]
    public void GetSkill_DefaultValue_ReturnsZero()
    {
        // Arrange
        var player = CreatePlayer();

        // Act
        var skillValue = player.GetSkill(new SkillId(323));

        // Assert
        Assert.Equal(0, skillValue);
    }

    [Fact]
    public void SetSkill_ValidValue_StoresCorrectly()
    {
        // Arrange
        var player = CreatePlayer();

        // Act
        player.SetSkill(new SkillId(323), 75);

        // Assert
        Assert.Equal(75, player.GetSkill(new SkillId(323)));
    }

    [Fact]
    public void SetSkill_OverMaximum_CapsAt100()
    {
        // Arrange
        var player = CreatePlayer();

        // Act
        player.SetSkill(new SkillId(323), 150);

        // Assert
        Assert.Equal(100, player.GetSkill(new SkillId(323)));
    }

    [Fact]
    public void SetSkill_MultipleSkills_StoresIndependently()
    {
        // Arrange
        var player = CreatePlayer();

        // Act
        player.SetSkill(new SkillId(323), 75);
        player.SetSkill(new SkillId(318), 50);
        player.SetSkill(new SkillId(324), 90);

        // Assert
        Assert.Equal(75, player.GetSkill(new SkillId(323)));
        Assert.Equal(50, player.GetSkill(new SkillId(318)));
        Assert.Equal(90, player.GetSkill(new SkillId(324)));
    }

    [Fact]
    public void TryImproveSkill_MaxedSkill_ReturnsFalse()
    {
        // Arrange
        var player = CreatePlayer();
        player.SetSkill(new SkillId(323), 100);

        // Act
        var improved = player.TryImproveSkill(new SkillId(323));

        // Assert
        Assert.False(improved);
        Assert.Equal(100, player.GetSkill(new SkillId(323)));
    }

    [Fact]
    public void TryImproveSkill_LowSkill_EventuallyImproves()
    {
        // Arrange
        var player = CreatePlayer();
        player.SetSkill(new SkillId(323), 10);

        // Act - Try 1000 times (should improve at least once)
        bool everImproved = false;
        int finalSkill = 10;
        
        for (int i = 0; i < 1000; i++)
        {
            if (player.TryImproveSkill(new SkillId(323)))
            {
                everImproved = true;
            }
            finalSkill = player.GetSkill(new SkillId(323));
        }

        // Assert
        // With 10% skill, improvement chance is 90% per attempt
        // After 1000 attempts, it's virtually guaranteed to improve
        Assert.True(everImproved);
        Assert.True(finalSkill > 10);
    }

    [Fact]
    public void TryImproveSkill_HighSkill_RarelyImproves()
    {
        // Arrange
        var player = CreatePlayer();
        player.SetSkill(new SkillId(323), 95);

        // Act - Try 100 times
        int improvementCount = 0;
        
        for (int i = 0; i < 100; i++)
        {
            if (player.TryImproveSkill(new SkillId(323)))
            {
                improvementCount++;
            }
        }

        // Assert
        // With 95% skill, improvement chance is only 5% per attempt
        // After 100 attempts, expected improvements: ~5
        // We'll check it's less than 20 (to avoid flaky tests)
        Assert.True(improvementCount < 20);
    }

    [Fact]
    public void TryImproveSkill_IncrementsByOne()
    {
        // Arrange
        var player = CreatePlayer();
        player.SetSkill(new SkillId(323), 50);

        // Act - Force improvement by trying many times
        int originalSkill = player.GetSkill(new SkillId(323));
        
        while (player.GetSkill(new SkillId(323)) == originalSkill)
        {
            player.TryImproveSkill(new SkillId(323));
        }

        // Assert
        Assert.Equal(originalSkill + 1, player.GetSkill(new SkillId(323)));
    }

    [Fact]
    public void Skills_MultipleCharacters_IndependentStorage()
    {
        // Arrange
        var player1 = CreatePlayer("Player1");
        var player2 = CreatePlayer("Player2");

        // Act
        player1.SetSkill(new SkillId(323), 75);
        player2.SetSkill(new SkillId(323), 25);

        // Assert
        Assert.Equal(75, player1.GetSkill(new SkillId(323)));
        Assert.Equal(25, player2.GetSkill(new SkillId(323)));
    }

    [Fact]
    public void TryImproveSkill_WithinCooldown_ReturnsFalse()
    {
        // Arrange
        var player = CreatePlayer();
        player.SetSkill(new SkillId(323), 10); // Low skill, high improvement chance

        // Act - First improvement should succeed (eventually)
        bool firstImproved = false;
        for (int i = 0; i < 1000 && !firstImproved; i++)
        {
            firstImproved = player.TryImproveSkill(new SkillId(323));
        }
        
        // Second immediate attempt should fail (cooldown active)
        bool secondImproved = player.TryImproveSkill(new SkillId(323));

        // Assert
        Assert.True(firstImproved, "First improvement should succeed with low skill");
        Assert.False(secondImproved, "Second improvement should fail due to cooldown");
    }

    [Fact]
    public void TryImproveSkill_DifferentSkills_IndependentCooldowns()
    {
        // Arrange
        var player = CreatePlayer();
        player.SetSkill(new SkillId(323), 10);
        player.SetSkill(new SkillId(318), 10);

        // Act - Improve kick
        bool kickImproved = false;
        for (int i = 0; i < 1000 && !kickImproved; i++)
        {
            kickImproved = player.TryImproveSkill(new SkillId(323));
        }
        
        // Improve dodge immediately (should work - different skill)
        bool dodgeImproved = false;
        for (int i = 0; i < 1000 && !dodgeImproved; i++)
        {
            dodgeImproved = player.TryImproveSkill(new SkillId(318));
        }

        // Assert
        Assert.True(kickImproved, "Kick should improve");
        Assert.True(dodgeImproved, "Dodge should improve independently of kick cooldown");
    }

    private static PlayerState CreatePlayer(string name = "TestPlayer")
    {
        return new PlayerState(
            id: 1,
            name: name,
            roomId: 1000,
            level: 10,
            characterClass: "Warrior",
            race: "Human",
            sex: Sex.Male
        );
    }
}

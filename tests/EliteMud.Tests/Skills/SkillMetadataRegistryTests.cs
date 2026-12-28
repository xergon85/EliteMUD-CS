using EliteMud.Game;

namespace EliteMud.Tests.Skills;

public sealed class SkillMetadataRegistryTests
{
    [Fact]
    public void GetById_ShouldReturnKickMetadata()
    {
        // Arrange
        var registry = CreateTestRegistry();
        
        // Act
        var kick = registry.GetById(new SkillId(323));
        
        // Assert
        Assert.NotNull(kick);
        Assert.Equal("kick", kick.Name);
        Assert.Equal(323, kick.Id.Value);
    }
    
    [Fact]
    public void GetById_ShouldReturnBackstabMetadata()
    {
        // Arrange
        var registry = CreateTestRegistry();
        
        // Act
        var backstab = registry.GetById(new SkillId(315));
        
        // Assert
        Assert.NotNull(backstab);
        Assert.Equal("backstab", backstab.Name);
        Assert.Equal(315, backstab.Id.Value);
    }
    
    [Fact]
    public void GetByName_ShouldBeCaseInsensitive()
    {
        // Arrange
        var registry = CreateTestRegistry();
        
        // Act
        var kickLower = registry.GetByName("kick");
        var kickUpper = registry.GetByName("KICK");
        var kickMixed = registry.GetByName("Kick");
        
        // Assert
        Assert.NotNull(kickLower);
        Assert.NotNull(kickUpper);
        Assert.NotNull(kickMixed);
        Assert.Same(kickLower, kickUpper);
        Assert.Same(kickLower, kickMixed);
    }
    
    [Fact]
    public void HasSkill_ShouldReturnTrueForExistingSkills()
    {
        // Arrange
        var registry = CreateTestRegistry();
        
        // Act & Assert
        Assert.True(registry.HasSkill(new SkillId(323))); // Kick
        Assert.True(registry.HasSkill(new SkillId(324)));
        Assert.True(registry.HasSkill(new SkillId(315)));
    }
    
    [Fact]
    public void HasSkill_ShouldReturnFalseForNonExistentSkills()
    {
        // Arrange
        var registry = CreateTestRegistry();
        
        // Act & Assert
        Assert.False(registry.HasSkill(new SkillId(999)));
    }
    
    [Fact]
    public void GetAll_ShouldReturnAllSkills()
    {
        // Arrange
        var registry = CreateTestRegistry();
        
        // Act
        var allSkills = registry.GetAll().ToList();
        
        // Assert
        Assert.Equal(14, allSkills.Count);
        Assert.Contains(allSkills, s => s.Name == "kick");
        Assert.Contains(allSkills, s => s.Name == "bash");
        Assert.Contains(allSkills, s => s.Name == "backstab");
        Assert.Contains(allSkills, s => s.Name == "rescue");
        Assert.Contains(allSkills, s => s.Name == "track");
        Assert.Contains(allSkills, s => s.Name == "dodge");
        Assert.Contains(allSkills, s => s.Name == "parry");
        Assert.DoesNotContain(allSkills, s => s.Name == "tumble");
        Assert.Contains(allSkills, s => s.Name == "second attack");
        Assert.Contains(allSkills, s => s.Name == "third attack");
        Assert.Contains(allSkills, s => s.Name == "fourth attack");
        Assert.Contains(allSkills, s => s.Name == "dual wield");
    }
    
    [Fact]
    public void Count_ShouldReturnCorrectNumber()
    {
        // Arrange
        var registry = CreateTestRegistry();
        
        // Act
        var count = registry.Count;
        
        // Assert
        Assert.Equal(14, count);
    }
    
    [Fact]
    public void GetById_ShouldReturnNullForNonExistentSkill()
    {
        // Arrange
        var registry = CreateTestRegistry();
        
        // Act
        var skill = registry.GetById(new SkillId(999));
        
        // Assert
        Assert.Null(skill);
    }
    
    [Fact]
    public void GetByName_ShouldReturnNullForNonExistentSkill()
    {
        // Arrange
        var registry = CreateTestRegistry();
        
        // Act
        var skill = registry.GetByName("nonexistent");
        
        // Assert
        Assert.Null(skill);
    }
    
    private static SkillMetadataRegistry CreateTestRegistry()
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

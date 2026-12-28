using EliteMud.Game;
using EliteMud.Server;

namespace EliteMud.Tests.Skills;

public sealed class SkillMetadataLoaderTests
{
    [Theory]
    [InlineData(304, "second attack")]
    [InlineData(315, "backstab")]
    [InlineData(317, "dual wield")]
    [InlineData(318, "dodge")]
    [InlineData(323, "kick")]
    [InlineData(324, "bash")]
    [InlineData(325, "rescue")]
    [InlineData(326, "third attack")]
    [InlineData(327, "fourth attack")]
    [InlineData(328, "parry")]
    [InlineData(333, "track")]
    [InlineData(363, "unfair fight")]
    [InlineData(377, "tail lash")]
    [InlineData(385, "pounce")]
    public void ShippedContent_MatchesLegacy(int id, string name)
    {
        var skills = ContentLoader.LoadSkills(FindContentRoot());
        Assert.Equal(14, skills.Count);
        var skill = skills[new SkillId(id)];
        Assert.Equal(name, skill.Name);
        Assert.Equal(id, skill.Id.Value);
    }

    [Fact]
    public void LoadSkills_ShouldLoadKickMetadata()
    {
        // Arrange
        var contentRoot = FindContentRoot();
        
        // Act
        var skills = ContentLoader.LoadSkills(contentRoot);
        
        // Assert
        Assert.True(skills.ContainsKey(new SkillId(323))); // Kick ID
        var kick = skills[new SkillId(323)];
        
        Assert.Equal(323, kick.Id.Value);
        Assert.Equal("kick", kick.Name);
        Assert.Equal("Active", kick.Type);
        Assert.Equal("Combat", kick.Category);
        Assert.Equal(1, kick.MinimumLevel);
        Assert.Equal(3, kick.WaitStateRounds);
        Assert.Equal(60, kick.SkillgainCooldown);
        
        // Check what using it does
        Assert.Null(kick.Mechanics);
        Assert.NotNull(kick.Use);
        Assert.Equal<WrittenCheck>(
            [new WrittenCheck.SkillRoll(
                "return ((10 - div(victimAC, 10)) * 2) + random(1,101) <= skillPercent", "checks[0].chance")],
            kick.Use.Checks);
        Assert.Equal((Position.Fighting, 0), (kick.Use.MinimumPosition, kick.Use.Requires.Count));
        Assert.Equal("damage", Assert.Single(kick.Use.OnHit).Kind);
        Assert.Empty(kick.Use.OnMiss);
        Assert.Equal(2, kick.Use.Messages.Count);
    }
    
    [Fact]
    public void LoadSkills_ShouldLoadBackstabMetadata()
    {
        // Arrange
        var contentRoot = FindContentRoot();
        
        // Act
        var skills = ContentLoader.LoadSkills(contentRoot);
        
        // Assert
        Assert.True(skills.ContainsKey(new SkillId(315))); // Backstab ID
        var backstab = skills[new SkillId(315)];
        
        Assert.Equal(315, backstab.Id.Value);
        Assert.Equal("backstab", backstab.Name);
        Assert.Equal("Active", backstab.Type);
        Assert.Equal("Stealth", backstab.Category);
        
        // Check what using it does
        Assert.Null(backstab.Mechanics);
        Assert.NotNull(backstab.Use);
        Assert.Equal(Position.Standing, backstab.Use.MinimumPosition);
        Assert.Equal<UseRequirement>(
            [
                new WornRequirement(EquipmentSlot.Wield, "You need to wield a weapon to make it a success."),
                new WieldedRequirement(DamageType.Stab, "Only piercing weapons can be used for backstabbing."),
                new VictimNotFightingRequirement("You can't backstab a fighting person, too alert!")
            ],
            backstab.Use.Requires);
        Assert.Equal<WrittenCheck>(
            [
                new WrittenCheck.SkillRoll("return victimAsleep or random(1,101) <= skillPercent", "checks[0].chance"),
                new WrittenCheck.ArmorRoll()
            ],
            backstab.Use.Checks);
        Assert.Equal("weapon_damage", Assert.Single(backstab.Use.OnHit).Kind);
        Assert.Equal("How can you sneak up on yourself?", backstab.Use.OnYourself);
    }
    
    [Fact]
    public void LoadSkills_ShouldLoadClassRestrictions()
    {
        // Arrange
        var contentRoot = FindContentRoot();
        
        // Act
        var skills = ContentLoader.LoadSkills(contentRoot);
        
        // Assert
        var kick = skills[new SkillId(323)];
        Assert.NotNull(kick.ClassRestrictions);
        
        // Warriors can learn kick at level 1
        Assert.True(kick.ClassRestrictions.ContainsKey("warrior"));
        var warriorRestriction = kick.ClassRestrictions["warrior"];
        Assert.Equal(1, warriorRestriction.MinLevel);
        Assert.Equal(95, warriorRestriction.MaxProficiency);
        Assert.Equal(10, warriorRestriction.Difficulty);
        
        // Magic Users cannot learn kick, so they aren't listed
        Assert.False(kick.ClassRestrictions.ContainsKey("magic-user"));
    }
    
    [Fact]
    public void LoadSkills_ShouldLoadDodgeAsPassiveSkill()
    {
        // Arrange
        var contentRoot = FindContentRoot();
        
        // Act
        var skills = ContentLoader.LoadSkills(contentRoot);
        
        // Assert
        Assert.True(skills.ContainsKey(new SkillId(318))); // Dodge ID
        var dodge = skills[new SkillId(318)];
        
        Assert.Equal("Passive", dodge.Type);
        Assert.Equal("Defensive", dodge.Category);
        Assert.Equal(0, dodge.WaitStateRounds); // Passive skills have no wait state
        
        // Check passive mechanics
        Assert.NotNull(dodge.Mechanics);
        Assert.Equal("return (random(1,250) + damage) < skillPercent", dodge.Mechanics.ActivationFormula);
        Assert.Equal("return math.max(0, damage - (level * 2))", dodge.Mechanics.EffectFormula);
    }
    
    [Fact]
    public void LoadSkills_ShouldLoadRequirementsAndEffects()
    {
        // Arrange
        var contentRoot = FindContentRoot();
        
        // Act
        var skills = ContentLoader.LoadSkills(contentRoot);
        
        // Assert
        var bash = skills[new SkillId(324)];
        Assert.Null(bash.Mechanics);
        Assert.NotNull(bash.Use);

        // Check requirements
        Assert.Equal(Position.Fighting, bash.Use.MinimumPosition);
        Assert.Equal<UseRequirement>(
            new WornRequirement(EquipmentSlot.Shield, "You need to have a shield, to bash something."),
            Assert.Single(bash.Use.Requires));

        // Check effects
        Assert.Equal(new[] { "damage", "wait" }, bash.Use.OnHit.Select(effect => effect.Kind));
        Assert.Equal("fall", Assert.Single(bash.Use.OnMiss).Kind);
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

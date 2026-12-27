using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Tests.Game;

/// <summary>What a character knows: one store and one rule for improving, for skills and spells alike.</summary>
public sealed class AbilityStoreTests
{
    private readonly AbilityStore _abilities = new();

    [Theory]
    [InlineData("skill")]
    [InlineData("spell")]
    public void AnAbility_IsKnownFrom0To100(string kind)
    {
        var ability = Ability(kind);
        Assert.Equal(0, _abilities.GetProficiency(ability));
        Assert.Empty(_abilities.Proficiencies);

        foreach (var (set, known) in new (byte, byte)[] { (75, 75), (100, 100), (101, 100), (255, 100), (0, 0) })
        {
            _abilities.SetProficiency(ability, set);
            Assert.Equal(known, _abilities.GetProficiency(ability));
        }
    }

    [Fact]
    public void ASkillAndASpellOfTheSameNumber_AreTwoAbilities()
    {
        AbilityId skill = new SkillId(333);
        AbilityId spell = new SpellId(333);
        AbilityId sameSkill = new SkillId(333);
        Assert.NotEqual(skill, spell);
        Assert.Equal(skill, sameSkill);

        _abilities.SetProficiency(skill, 100);
        _abilities.SetProficiency(spell, 1);
        ImproveSoon(spell);

        Assert.Equal(100, _abilities.GetProficiency(skill));
        Assert.Equal(2, _abilities.GetProficiency(spell));
        Assert.Equal([skill, spell], _abilities.Proficiencies.Keys);
        Assert.Equal([spell], _abilities.ImprovedAt.Keys);
    }

    [Theory]
    [InlineData("skill")]
    [InlineData("spell")]
    public void At100_ItNeverImproves(string kind)
    {
        _abilities.SetProficiency(Ability(kind), 100);

        NeverImproves(Ability(kind));

        Assert.Equal(100, _abilities.GetProficiency(Ability(kind)));
    }

    [Theory]
    [InlineData("skill")]
    [InlineData("spell")]
    public void WithinTheCooldown_ItDoesntImprove_AndAfterItDoes(string kind)
    {
        var ability = Ability(kind);
        _abilities.SetProficiency(ability, 1);
        var recently = DateTime.UtcNow.AddSeconds(30 - CombatConstants.SkillgainCooldownSeconds);
        _abilities.SetImprovedAt(ability, recently);

        NeverImproves(ability);
        Assert.Equal(recently, _abilities.ImprovedAt[ability]);

        _abilities.SetImprovedAt(ability, DateTime.UtcNow.AddSeconds(-1 - CombatConstants.SkillgainCooldownSeconds));
        var before = DateTime.UtcNow;
        ImproveSoon(ability);

        Assert.Equal(2, _abilities.GetProficiency(ability));
        Assert.InRange(_abilities.ImprovedAt[ability], before, DateTime.UtcNow);
        NeverImproves(ability);
    }

    /// <summary>A roll of 0 to 99 has to be above the proficiency: half the time at 49%, and never at 99%.</summary>
    [Theory]
    [InlineData("skill")]
    [InlineData("spell")]
    public void TheBetterItIsKnown_TheSmallerTheChance(string kind)
    {
        var improved = Enumerable.Range(0, 4000).Count(_ =>
        {
            var fresh = new AbilityStore();
            fresh.SetProficiency(Ability(kind), 49);
            return fresh.TryImprove(Ability(kind));
        });
        Assert.InRange(improved, 1700, 2300); // more than 9 standard deviations either way

        _abilities.SetProficiency(Ability(kind), 99);
        NeverImproves(Ability(kind));
    }

    [Fact]
    public void ImprovingASkill_DoesntHoldUpASpell()
    {
        AbilityId skill = new SkillId(333);
        AbilityId spell = new SpellId(333);

        ImproveSoon(skill);
        ImproveSoon(spell);

        Assert.Equal(1, _abilities.GetProficiency(skill));
        Assert.Equal(1, _abilities.GetProficiency(spell));
    }

    [Fact]
    public void AnEmptyAbility_IsRefused_AndNothingIsStored()
    {
        Assert.Throws<ArgumentException>(() => { _abilities.GetProficiency(default); });
        Assert.Throws<ArgumentException>(() => _abilities.SetProficiency(default, 50));
        Assert.Throws<ArgumentException>(() => _abilities.SetImprovedAt(default, DateTime.UtcNow));
        Assert.Throws<ArgumentException>(() => { _abilities.TryImprove(default); });
        Assert.Empty(_abilities.Proficiencies);
        Assert.Empty(_abilities.ImprovedAt);

        foreach (var who in new ICombatant[] { new PlayerState(1, "Thor", 1), Mob() })
        {
            Assert.Throws<ArgumentException>(() => { who.GetProficiency(default); });
            Assert.Throws<ArgumentException>(() => { who.TryImprove(default); });
        }
    }

    /// <summary>What the store shows follows its changes, but can't be cast to something that writes past its checks.</summary>
    [Fact]
    public void WhatTheStoreShows_CantBeWrittenTo()
    {
        AbilityId track = new SkillId(333);
        var time = new DateTime(2026, 1, 23, 12, 34, 56, DateTimeKind.Utc);
        var proficiencies = Assert.IsAssignableFrom<IDictionary<AbilityId, byte>>(_abilities.Proficiencies);
        var improvedAt = Assert.IsAssignableFrom<IDictionary<AbilityId, DateTime>>(_abilities.ImprovedAt);
        _abilities.SetProficiency(track, 75);
        _abilities.SetImprovedAt(track, time);

        Assert.Throws<NotSupportedException>(() => proficiencies[track] = 255);
        Assert.Throws<NotSupportedException>(() => proficiencies.Add(default, 50));
        Assert.Throws<NotSupportedException>(() => improvedAt[track] = DateTime.UtcNow);
        Assert.Throws<NotSupportedException>(() => improvedAt.Add(default, DateTime.UtcNow));

        Assert.Equal(75, Assert.Single(_abilities.Proficiencies).Value);
        Assert.Equal(time, Assert.Single(_abilities.ImprovedAt).Value);
    }

    [Fact]
    public void APlayer_AnswersFromTheirStore()
    {
        var thor = new PlayerState(1, "Thor", 1);
        thor.SetProficiency(new SkillId(333), 75);
        thor.SetProficiency(new SpellId(32), 100);

        ICombatant who = thor;
        Assert.Equal(75, who.GetProficiency(new SkillId(333)));
        Assert.Equal(100, who.GetProficiency(new SpellId(32)));
        Assert.Equal(75, thor.Abilities.GetProficiency(new SkillId(333)));
        Assert.False(who.TryImprove(new SpellId(32)));
    }

    [Fact]
    public void Load_FillsAStoreWithWhatIsKnown_AndWhenItImproved()
    {
        AbilityId track = new SkillId(333);
        AbilityId bless = new SpellId(3);
        var time = new DateTime(2026, 1, 23, 12, 34, 56, DateTimeKind.Utc);

        _abilities.Load([new KnownAbility(track, 75, time), new KnownAbility(bless, 40)]);

        Assert.Equal(75, _abilities.GetProficiency(track));
        Assert.Equal(40, _abilities.GetProficiency(bless));
        Assert.Equal([track, bless], _abilities.Proficiencies.Keys);
        Assert.Equal(time, Assert.Single(_abilities.ImprovedAt).Value);
    }

    [Fact]
    public void EachMob_HasAStoreOfItsOwn()
    {
        var bash = new SkillId(324);
        var guard = Mob().Definition with { Skills = [new KnownAbility(bash, 60)] };
        var first = new MobInstance(1, guard);
        var second = new MobInstance(2, guard);

        first.SetProficiency(bash, 5);

        Assert.Equal(5, first.GetProficiency(bash));
        Assert.Equal(60, second.GetProficiency(bash));
        Assert.Equal(60, new MobInstance(3, guard).GetProficiency(bash));
    }

    [Fact]
    public void AMob_KnowsEverySpellAndNoSkill_AndNeverImproves()
    {
        ICombatant mob = Mob();

        foreach (var number in new[] { 1, 32, 333, 999 })
        {
            Assert.Equal(100, mob.GetProficiency(new SpellId(number)));
            Assert.Equal(0, mob.GetProficiency(new SkillId(number)));
            for (var attempt = 0; attempt < 100; attempt++)
            {
                Assert.False(mob.TryImprove(new SpellId(number)));
                Assert.False(mob.TryImprove(new SkillId(number)));
            }

            Assert.Equal(0, mob.GetProficiency(new SkillId(number)));
        }
    }

    private static AbilityId Ability(string kind)
    {
        if (kind == "skill")
        {
            return new SkillId(333);
        }

        return new SpellId(333);
    }

    /// <summary>For an ability at 0 or 1%, where one try in a hundred or two fails.</summary>
    private void ImproveSoon(AbilityId ability) =>
        Assert.Contains(Enumerable.Range(0, 100), _ => _abilities.TryImprove(ability));

    private void NeverImproves(AbilityId ability) =>
        Assert.DoesNotContain(Enumerable.Range(0, 1000), _ => _abilities.TryImprove(ability));

    private static MobInstance Mob() => new(1, new MobDefinition(
        200, "guard", "a guard", "Someone is here.", "Desc", 1, "Human", "None",
        [], new StatBlock(10, 10, 10, 10, 10, 10), [], 10, 1000, 0, [], null));
}

using EliteMud.Application.Combat;
using EliteMud.Application.Skills;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using EliteMud.Server;
using EliteMud.Tests.Ai;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Stats;

/// <summary>
/// The to-hit bonus is worked out from the effective stats it names, and the melee roll takes it once: strength's
/// to-hit (str_app), hitroll, (int − 13) / 3 and (wis − 13) / 3.
/// The roll: a level 1 warrior has THAC0 20; the victim, with AC 100 and dexterity 12, is at (100 − 20) / 10 = 8, so
/// a roll of 12 − bonus or more hits.
/// </summary>
public sealed class ToHitTests
{
    private static readonly string Content = Path.Combine(RealWorld.RepositoryRoot, "content");
    private static readonly RulesContent Rules = RulesContentLoader.Load(Content).Rules;

    private readonly EffectiveStats _stats = new(Rules);
    private readonly PlayerState _victim = Player("human", strength: 13, intelligence: 13, wisdom: 13);

    public ToHitTests()
    {
        _victim.Dexterity = 12;
    }

    /// <summary>
    /// 18/51 is str_app row 18/51–18/75: +2. Intelligence 16 gives 1, wisdom 13 nothing; hitroll 1 + ring 3 + Bless 2
    /// is 6. So 9, then 6 without the ring, then 4 when Bless is gone too.
    /// </summary>
    [Fact]
    public void ARingAndBless_RaiseHitroll_AndTheMeleeRollTakesTheBonusOnce()
    {
        var attacker = Player("human", strength: 18, intelligence: 16, wisdom: 13);
        attacker.StrengthAdd = 51;
        attacker.Hitroll = 1;
        attacker.Equip(Ring(3), EquipmentSlot.FingerRight);
        attacker.AddAffect(new Affect
        {
            Type = AffectType.Bless, Location = AffectLocation.Hitroll, Modifier = 2, DurationHours = 0
        });

        Assert.Equal(6, _stats.Read<Hitroll>(attacker).Value);
        Assert.Equal(6, _stats.Get(attacker, AffectLocation.Hitroll));
        AssertToHit(attacker, 9);

        attacker.Unequip(EquipmentSlot.FingerRight);
        AssertToHit(attacker, 6);

        attacker.TickAffects();
        Assert.Empty(attacker.Affects);
        AssertToHit(attacker, 4);
        Assert.Equal(1, attacker.Hitroll);
    }

    /// <summary>A mob has no 18/xx: strength 18 is +1; hitroll 2; intelligence and wisdom 10 are (−3) / 3 = −1 each.</summary>
    [Fact]
    public void AMob_HasNoExceptionalStrength()
    {
        var mob = new MobInstance(1, new MobDefinition(
            100, "guard", "a guard", "A guard is here.", "Desc", 10, "Human", "None",
            [], new StatBlock(18, 13, 10, 10, 13, 13), [], 40, 100, 0, [], new MobCombat(2, 0)));

        Assert.Equal(1 + 2 - 1 - 1, _stats.Read<ToHit>(mob).Value);
    }

    /// <summary>A human's intelligence stops at 18 before it counts: (18 − 13) / 3 = 1, not (24 − 13) / 3 = 3.</summary>
    [Fact]
    public void AnInputBeyondItsLimit_CountsAtTheLimit()
    {
        var attacker = Player("human", strength: 13, intelligence: 18, wisdom: 13);
        attacker.AddAffect(new Affect
        {
            Type = AffectType.Bless, Location = AffectLocation.Intelligence, Modifier = 6, DurationHours = 5
        });

        Assert.Equal(1, _stats.Read<ToHit>(attacker).Value);
    }

    /// <summary>C# division rounds toward 0, as legacy's C does: (11 − 13) / 3 = 0 and (9 − 13) / 3 = −1.</summary>
    [Fact]
    public void InputsBelow13_RoundTowardZero()
    {
        var attacker = Player("human", strength: 13, intelligence: 11, wisdom: 9);

        AssertToHit(attacker, -1);
    }

    /// <summary>The bonus, and the melee roll that just hits and just misses with it.</summary>
    private void AssertToHit(PlayerState attacker, int bonus)
    {
        Assert.Equal(bonus, _stats.Read<ToHit>(attacker).Value);
        Assert.True(Roll(12 - bonus).Hits(attacker, _victim));
        Assert.False(Roll(11 - bonus).Hits(attacker, _victim));
    }

    private static MeleeRoll Roll(int dice)
    {
        var skills = new SkillMetadataRegistry(ContentLoader.LoadSkills(Content));
        var formulas = new FormulaEvaluator(new Random(1));
        var random = new FixedRandom(dice);
        return new MeleeRoll(
            new CombatCalculator(new DodgeSkill(skills, formulas), new ParrySkill(skills, formulas), random),
            new EffectiveStats(Rules, random));
    }

    private static PlayerState Player(string race, int strength, int intelligence, int wisdom) =>
        new(1, "Tester", 3001, level: 1, "warrior", race, sex: 1)
        {
            Strength = (sbyte)strength,
            Intelligence = (sbyte)intelligence,
            Wisdom = (sbyte)wisdom,
            Dexterity = 13,
            Movement = 100,
            Position = Position.Standing
        };

    private static ObjectInstance Ring(int hitroll) => new(1, new ObjectDefinition(
        1, "ring", "a ring", "A ring lies here.", "Desc", "Worn",
        [], [], null, [], 1, 100, [new ObjectAffect(AffectLocation.Hitroll, hitroll)]));
}

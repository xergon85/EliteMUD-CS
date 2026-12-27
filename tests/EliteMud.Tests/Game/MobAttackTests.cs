using EliteMud.Game;

namespace EliteMud.Tests.Game;

/// <summary>Which line of a mob's list a roll draws, and what its blow is when it has none (docs/intents/53-mob-attacks.md).</summary>
public class MobAttackTests
{
    private static readonly Dice Dice = new(1, 4, 0);

    [Theory]
    [InlineData(1, 0)]
    [InlineData(20, 0)]
    [InlineData(21, 1)]
    [InlineData(30, 1)]
    [InlineData(31, 2)]
    [InlineData(100, 2)]
    public void EachLine_HasAsManyRollsAsItsChance(int roll, int line) => AssertDraws([20, 10, 70], roll, line);

    [Theory]
    [InlineData(30, 1)]
    [InlineData(31, 0)]
    [InlineData(100, 0)]
    public void ChancesUnder100_LeaveTheRestToTheFirstLine(int roll, int line) => AssertDraws([20, 10], roll, line);

    /// <summary>The real content has chances of 0 and 870.</summary>
    [Theory]
    [InlineData(1, 1)]
    [InlineData(100, 1)]
    public void ChancesOver100_DontFail(int roll, int line) => AssertDraws([0, 870, 50], roll, line);

    [Fact]
    public void TheFirstBlow_IsTheFirstThatIsOne()
    {
        var bite = new MobAttack.Blow(10, DamageType.Bite, Dice);
        var mob = Mob([
            Spell(20), bite, new MobAttack.Blow(70, DamageType.Sting, Dice)
        ]);

        Assert.Same(bite, mob.FirstBlow);
    }

    /// <summary>With only a spell written there is still a blow, its level's and race's.</summary>
    [Fact]
    public void WithoutABlowInItsList_ItsLevelAndRaceDecide()
    {
        var expected = new MobAttack.Blow(100, DamageType.Bite, new Dice(1, 15, 15));

        Assert.Equal(expected, Mob([]).FirstBlow);
        Assert.Equal(expected, Mob([]).Draw(1));
        Assert.Equal(expected, Mob([Spell(100)]).FirstBlow);
    }

    private static MobAttack.CastSpell Spell(int chance) =>
        new(chance, new SpellId(28), new MobAttack.SpellNumbers(6, "1d0+75"));

    private static void AssertDraws(int[] chances, int roll, int line)
    {
        var mob = Mob([.. chances.Select(chance => new MobAttack.Blow(chance, DamageType.Hit, Dice))]);

        Assert.Same(mob.Attacks[line], mob.Draw(roll));
    }

    private static MobDefinition Mob(IReadOnlyList<MobAttack> attacks) => new(
        100, "wolf", "a wolf", "A wolf is here.", "Desc", 30, "Hound", "None",
        new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
        new List<string>(), 10, 100, 0, attacks, null);
}

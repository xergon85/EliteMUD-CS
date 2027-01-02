using EliteMud.Application.Characters;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Server;
using EliteMud.Tests.Server;

namespace EliteMud.Tests.Characters;

/// <summary>
/// How many things and how many pounds someone can carry, and what a thing weighs (docs/intents/77-how-much-you-can-carry.md).
/// </summary>
public sealed class CarryLimitsTests
{
    private static readonly RulesContent Rules =
        RulesContentLoader.Load(Path.Combine(RealWorld.RepositoryRoot, "content")).Rules;

    private readonly CarryLimits _limits = new(new EffectiveStats(Rules));
    private int _ids;

    [Theory]
    [InlineData(1, 16, 13)]
    [InlineData(50, 16, 38)]
    [InlineData(3, 17, 14)] // each half is rounded down by itself
    public void HandsAreFull_WithAsManyThingsAsTheyCanCarry(int level, int dexterity, int most)
    {
        var thor = Human(level);
        thor.Dexterity = (sbyte)dexterity;
        for (var carried = 0; carried < most; carried++)
        {
            Assert.False(_limits.HandsAreFull(thor));
            thor.AddToInventory(Thing());
        }

        Assert.True(_limits.HandsAreFull(thor));
    }

    [Theory]
    [InlineData(1, 16, 0, 195)]
    [InlineData(50, 18, 0, 255)]
    [InlineData(50, 18, 90, 330)]
    public void IsTooHeavy_AboveWhatTheirStrengthCarries(int level, int strength, int strengthAdd, int most)
    {
        var thor = Human(level);
        (thor.Strength, thor.StrengthAdd) = ((sbyte)strength, (sbyte)strengthAdd);

        Assert.False(_limits.IsTooHeavy(thor, Thing(most)));
        Assert.True(_limits.IsTooHeavy(thor, Thing(most + 1)));

        thor.AddToInventory(Thing(100));
        Assert.False(_limits.IsTooHeavy(thor, Thing(most - 100)));
        Assert.True(_limits.IsTooHeavy(thor, Thing(most - 99)));
    }

    /// <summary>Level 5 with strength and dexterity 10.</summary>
    [Fact]
    public void AMob_HasTheSameLimits()
    {
        var rat = new MobInstance(1, new MobDefinition(
            100, "rat", "a rat", "A rat is here.", "Desc", 5, "Animal", "None",
            new List<string>(), new StatBlock(10, 10, 10, 10, 10, 10),
            new List<string>(), 10, 10, 0, new List<MobAttack>(), null));

        Assert.False(_limits.IsTooHeavy(rat, Thing(115)));
        Assert.True(_limits.IsTooHeavy(rat, Thing(116)));

        for (var carried = 0; carried < 12; carried++)
        {
            Assert.False(_limits.HandsAreFull(rat));
            rat.AddToInventory(Thing());
        }

        Assert.True(_limits.HandsAreFull(rat));
    }

    /// <summary>Legacy: the third column of str_app, constants.c</summary>
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 0, 3)]
    [InlineData(2, 0, 3)]
    [InlineData(3, 0, 10)]
    [InlineData(4, 0, 25)]
    [InlineData(5, 0, 55)]
    [InlineData(6, 0, 80)]
    [InlineData(7, 0, 90)]
    [InlineData(8, 0, 100)]
    [InlineData(9, 0, 100)]
    [InlineData(10, 0, 115)]
    [InlineData(11, 0, 115)]
    [InlineData(12, 0, 140)]
    [InlineData(13, 0, 140)]
    [InlineData(14, 0, 170)]
    [InlineData(15, 0, 170)]
    [InlineData(16, 0, 195)]
    [InlineData(17, 0, 220)]
    [InlineData(17, 100, 220)]
    [InlineData(18, 0, 255)]
    [InlineData(18, 1, 280)]
    [InlineData(18, 50, 280)]
    [InlineData(18, 51, 305)]
    [InlineData(18, 75, 305)]
    [InlineData(18, 76, 330)]
    [InlineData(18, 90, 330)]
    [InlineData(18, 91, 380)]
    [InlineData(18, 99, 380)]
    [InlineData(18, 100, 480)]
    [InlineData(19, 0, 640)]
    [InlineData(20, 0, 700)]
    [InlineData(21, 0, 810)]
    [InlineData(22, 0, 970)]
    [InlineData(23, 0, 1130)]
    [InlineData(24, 0, 1440)]
    [InlineData(25, 0, 1750)]
    public void EachStrength_CarriesItsPounds(int strength, int strengthAdd, int pounds) =>
        Assert.Equal(pounds, StrengthApply.Carry(strength, strengthAdd));

    [Fact]
    public void AThing_WeighsWhatIsInItToo_BagsInBagsIncluded()
    {
        var pouch = Thing(2);
        pouch.AddItem(Thing(3));
        var bag = Thing(5);
        bag.AddItem(pouch);
        bag.AddItem(Thing(10));

        Assert.Equal(20, bag.Weight);

        Assert.True(bag.RemoveItem(pouch));
        Assert.Equal(15, bag.Weight);
    }

    /// <summary>A pile that someone dropped weighs nothing. Money in the zone files weighs what its file says.</summary>
    [Fact]
    public void Coins_AreAsHeavyAsAnyOtherThing()
    {
        var pile = new ObjectInstance(++_ids, Coins.Pile(500, Random.Shared));
        var pouch = new ObjectInstance(++_ids, pile.Definition with { Weight = 100 });
        Assert.Equal(0, pile.Weight);
        Assert.Equal(100, pouch.Weight);

        var thor = Human(level: 1);
        thor.AddToInventory(Thing(195));
        Assert.False(_limits.IsTooHeavy(thor, pile));
        Assert.True(_limits.IsTooHeavy(thor, pouch));

        thor.AddToInventory(Thing(1));
        Assert.True(_limits.IsTooHeavy(thor, pile));
    }

    [Theory]
    [InlineData(true, "Take")]
    [InlineData(true, "take", "Head")]
    [InlineData(false, "Head")]
    [InlineData(false)]
    public void WhetherItCanBeTaken_IsInItsWearSlots_InAnyCase(bool can, params string[] wearSlots) =>
        Assert.Equal(can, (Thing().Definition with { WearSlots = wearSlots }).CanBeTaken);

    private static PlayerState Human(int level) => new(1, "Thor", 1, (byte)level, "warrior", "human", sex: Sex.Male);

    private ObjectInstance Thing(int weight = 1) => new(++_ids, new ObjectDefinition(
        _ids, "thing", "a thing", "A thing lies here.", "Desc", "Other", ["Take"], [], null, [], weight, 10, []));
}

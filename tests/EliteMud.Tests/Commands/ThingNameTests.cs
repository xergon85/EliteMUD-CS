using EliteMud.Application.Commands.Shared;
using EliteMud.Game;

namespace EliteMud.Tests.Commands;

/// <summary>What a typed name means in any list of things (docs/intents/72-one-place-finds-things.md).</summary>
public sealed class ThingNameTests
{
    private static readonly ObjectInstance LongSword = Thing(1, "sword long", "a long sword");
    private static readonly ObjectInstance Bag = Thing(2, "bag", "a bag");
    private static readonly ObjectInstance ShortSword = Thing(3, "sword short", "a short sword");
    private static readonly ObjectInstance Dagger = Thing(4, "dagger", "a dagger");
    private static readonly ObjectInstance FloorSword = Thing(5, "sword", "a sword");

    private static readonly ObjectInstance[] Carried = [LongSword, Bag, ShortSword];
    private static readonly ObjectInstance[] Floor = [Dagger, FloorSword];

    [Theory]
    [InlineData("sword", new[] { 1 }, new[] { 5 })]
    [InlineData("SWORD", new[] { 1 }, new[] { 5 })]
    [InlineData("long", new[] { 1 }, new int[0])]
    [InlineData("2.sword", new[] { 3 }, new int[0])]
    [InlineData("all.sword", new[] { 1, 3 }, new[] { 5 })]
    [InlineData("ALL.sword", new[] { 1, 3 }, new[] { 5 })]
    [InlineData("all", new[] { 1, 2, 3 }, new[] { 4, 5 })]
    [InlineData("swo", new int[0], new int[0])]
    [InlineData("sword long", new int[0], new int[0])]
    public void AName_MeansTheSameInEveryPlace(string typed, int[] carried, int[] floor)
    {
        var name = ThingName.Parse(typed)!;

        Assert.Equal(carried, Ids(name.In(Carried)));
        Assert.Equal(floor, Ids(name.In(Floor)));
    }

    [Theory]
    [InlineData("x.sword")]
    [InlineData("0.sword")]
    [InlineData("-1.sword")]
    [InlineData(".sword")]
    [InlineData("all.")]
    [InlineData("2.")]
    [InlineData("2147483648.sword")]
    [InlineData("")]
    [InlineData(" ")]
    public void WhatCantNameAnything_IsRefused(string typed) => Assert.Null(ThingName.Parse(typed));

    [Fact]
    public void TheFirstPlaceWithAMatch_Answers_AndEachCountsFromOne()
    {
        ObjectInstance[] hands = [Thing(1, "bag", "a bag")];
        ObjectInstance[] floor = [Thing(2, "bag", "a bag"), Thing(3, "bag", "a bag")];

        Assert.Equal(1, ThingName.Parse("bag")!.OneIn(hands, floor)?.InstanceId);
        Assert.Equal(3, ThingName.Parse("2.bag")!.OneIn(hands, floor)?.InstanceId);
        Assert.Null(ThingName.Parse("3.bag")!.OneIn(hands, floor));
        Assert.Equal([1], Ids(ThingName.Parse("all.bag")!.In(hands, floor)));
    }

    [Theory]
    [InlineData("all")]
    [InlineData("all.sword")]
    public void Several_AreNeverOne(string typed)
    {
        var name = ThingName.Parse(typed)!;

        Assert.True(name.Several);
        Assert.Null(name.OneIn(Carried, Floor));
    }

    [Fact]
    public void AThing_IsFoundByItsKeywords_AndNotByWhatPlayersSee()
    {
        ObjectInstance[] things =
            [Thing(1, "scroll", "a scroll of invisibility"), Thing(2, "towel wet", "a wet towel (dripping)"), Thing(3, "Beer", "a glass")];

        Assert.Equal(1, ThingName.Parse("scroll")!.OneIn(things)?.InstanceId);
        Assert.Equal(2, ThingName.Parse("wet")!.OneIn(things)?.InstanceId);
        Assert.Equal(3, ThingName.Parse("beer")!.OneIn(things)?.InstanceId);
        Assert.Null(ThingName.Parse("invisibility")!.OneIn(things));
        Assert.Null(ThingName.Parse("dripping")!.OneIn(things));
        Assert.Null(ThingName.Parse("glass")!.OneIn(things));
    }

    [Fact]
    public void WhatIsFound_IsACopy()
    {
        var place = new List<ObjectInstance> { LongSword, Bag };

        var found = ThingName.Parse("all")!.In(place);
        place.Clear();

        Assert.Equal([1, 2], Ids(found));
    }

    private static IEnumerable<int> Ids(IEnumerable<ObjectInstance> things) => things.Select(thing => thing.InstanceId);

    private static ObjectInstance Thing(int id, string keywords, string shortDescription) => new(id, new ObjectDefinition(
        id, keywords, shortDescription, "Something lies here.", "Desc", "Other", ["Take"], [], null, [], 1, 10, []));
}

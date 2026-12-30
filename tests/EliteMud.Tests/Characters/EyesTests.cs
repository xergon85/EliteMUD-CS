using EliteMud.Application.Characters;
using EliteMud.Game;
using EliteMud.Tests.Combat;

namespace EliteMud.Tests.Characters;

/// <summary>
/// What one reader sees and calls others (docs/intents/71-who-a-blind-character-can-see.md), and things
/// (docs/intents/75-something-in-your-hands.md).
/// </summary>
public sealed class EyesTests : MobFight
{
    private readonly PlayerState _runa = new(501, "Runa", Yard);
    private readonly PlayerState _thor = new(502, "thor", Yard);

    [Fact]
    public void Herself_SheAlwaysSees_AndCallsYou()
    {
        AssertSees(Sight.Standard, _runa, _runa, "you");

        Blind(_runa);

        AssertSees(Sight.Standard, _runa, _runa, "you");
    }

    [Fact]
    public void SomeoneSheSees_HasTheirName_AsItIsSpelled()
    {
        AssertSees(Sight.Standard, _runa, Orc(Bite), "an orc");
        AssertSees(Sight.Standard, _runa, _thor, "thor");
    }

    [Fact]
    public void SomeoneSheDoesntSee_IsSomeone()
    {
        Blind(_runa);

        AssertDoesntSee(Sight.Standard, _runa, Orc(Bite));
        AssertDoesntSee(Sight.Standard, _runa, _thor);
    }

    [Fact]
    public void AMobsEyes_AreLikeAnyones()
    {
        var orc = Orc(Bite);
        AssertSees(Sight.Standard, orc, _runa, "Runa");

        Blind(orc);

        AssertDoesntSee(Sight.Standard, orc, _runa);
        AssertSees(Sight.Standard, orc, orc, "you");
    }

    [Fact]
    public void AnotherReason_CountsToo_ButNotForThemselves()
    {
        var sight = new Sight([.. Sight.Standard.InOrder, new NobodySeesThor()]);
        var orc = Orc(Bite);

        AssertDoesntSee(sight, _runa, _thor);
        AssertDoesntSee(sight, orc, _thor);
        AssertSees(sight, _runa, orc, "an orc");
        AssertSees(sight, _thor, _thor, "you");

        Blind(_runa);
        AssertDoesntSee(sight, _runa, orc);
    }

    /// <summary>Eyes made before she was blinded don't see either.</summary>
    [Fact]
    public void TheyLookWhenTheyAreAsked()
    {
        var eyes = Sight.Standard.Of(_runa);
        Assert.True(eyes.See(_thor));

        Blind(_runa);

        Assert.False(eyes.See(_thor));
    }

    [Fact]
    public void WhatSheSawWhenItHappened_Counts_ForThatOneOnly()
    {
        var orc = Orc(Bite);
        var before = Sight.Standard.Of(_runa).AsWhen(orc, seen: false);
        Assert.Equal((false, "someone"), (before.See(orc), before.Name(orc)));
        Assert.Equal((true, "thor"), (before.See(_thor), before.Name(_thor)));

        Blind(_runa);

        var after = Sight.Standard.Of(_runa).AsWhen(orc, seen: true);
        Assert.Equal((true, "an orc"), (after.See(orc), after.Name(orc)));
        Assert.Equal((false, "someone"), (after.See(_thor), after.Name(_thor)));
    }

    [Fact]
    public void AThing_HasItsName_UntilTheReaderIsBlind()
    {
        var thing = Item("Armor").Definition;
        foreach (var reader in new ICombatant[] { _runa, Orc(Bite) })
        {
            var eyes = Sight.Standard.Of(reader);
            Assert.Equal((true, "a thing"), (eyes.See(thing), eyes.Name(thing)));

            Blind(reader);

            Assert.Equal((false, "something"), (eyes.See(thing), eyes.Name(thing)));
        }
    }

    [Fact]
    public void AReasonOfTheThingsOwn_HidesOnlyThatThing()
    {
        var cloak = Item("Armor").Definition with { ShortDescription = "a cloak" };
        var eyes = new Sight([.. Sight.Standard.InOrder, new NobodySeesTheCloak()]).Of(_runa);

        Assert.Equal((false, "something"), (eyes.See(cloak), eyes.Name(cloak)));
        Assert.True(eyes.See(Item("Armor").Definition));
        Assert.True(eyes.See(_thor));
    }

    private static void AssertSees(Sight sight, ICombatant reader, ICombatant other, string name)
    {
        var eyes = sight.Of(reader);
        Assert.Same(reader, eyes.Reader);
        Assert.True(eyes.See(other));
        Assert.Equal(name, eyes.Name(other));
    }

    private static void AssertDoesntSee(Sight sight, ICombatant reader, ICombatant other)
    {
        var eyes = sight.Of(reader);
        Assert.False(eyes.See(other));
        Assert.Equal("someone", eyes.Name(other));
    }

    private static void Blind(ICombatant who) => who.AddAffect(new Affect
    {
        Source = AffectSource.File(1), Name = "Blindness", DurationHours = 5, InvocationLevel = 10, Flag = Blindness.Flag
    });

    private sealed class NobodySeesThor : ISightRule
    {
        public bool CanSee(ICombatant viewer, ICombatant other) => other.Name != "thor";

        public bool CanSee(ICombatant viewer, ObjectDefinition thing) => true;
    }

    private sealed class NobodySeesTheCloak : ISightRule
    {
        public bool CanSee(ICombatant viewer, ICombatant other) => true;

        public bool CanSee(ICombatant viewer, ObjectDefinition thing) => thing.ShortDescription != "a cloak";
    }
}

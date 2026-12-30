using EliteMud.Application.Characters;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Tests.Combat;

namespace EliteMud.Tests.Commands;

/// <summary>
/// The things around someone, all of them or only those they see, in the three places
/// (docs/intents/75-something-in-your-hands.md).
/// </summary>
public sealed class ThingsTests : MobFight
{
    private readonly PlayerState _runa = new(501, "Runa", Yard);
    private int _things;

    [Fact]
    public void SeenBy_HasNothingForTheBlind_AndAroundHasItAll()
    {
        var things = new Things(World, Sight.Standard);
        var floor = OnTheFloor("a dagger");
        var orc = Orc(Bite);
        foreach (var (who, carried, worn) in new[]
                 {
                     ((ICombatant)_runa, Carry(_runa, "a sword"), Wear(_runa, "a ring")),
                     (orc, Carry(orc, "a sword"), Wear(orc, "a ring"))
                 })
        {
            AssertPlaces(things.SeenBy(who), [carried], [worn], [floor]);
            AssertPlaces(things.Around(who), [carried], [worn], [floor]);

            Blind(who);

            AssertPlaces(things.SeenBy(who), [], [], []);
            AssertPlaces(things.Around(who), [carried], [worn], [floor]);
        }
    }

    /// <summary>What is left out doesn't move the rest.</summary>
    [Fact]
    public void SeenBy_LeavesOutOnlyWhatIsHidden_AndKeepsTheOrder()
    {
        var things = new Things(World, new Sight([.. Sight.Standard.InOrder, new NobodySees("a cloak")]));
        Carry(_runa, "a sword");
        Carry(_runa, "a cloak");
        Carry(_runa, "a helmet");

        Assert.Equal(["a helmet", "a sword"], Names(things.SeenBy(_runa).Carried));
        Assert.Equal(["a helmet", "a cloak", "a sword"], Names(things.Around(_runa).Carried));
    }

    [Fact]
    public void Meant_IsAllThereIsForAll_AndWhatTheySeeForAnyOtherName()
    {
        var things = new Things(World, Sight.Standard);
        Carry(_runa, "a sword");
        Blind(_runa);

        Assert.Single(things.Meant(_runa, ThingName.Parse("all")!).Carried);
        Assert.Empty(things.Meant(_runa, ThingName.Parse("all.thing")!).Carried);
        Assert.Empty(things.Meant(_runa, ThingName.Parse("thing")!).Carried);
    }

    [Fact]
    public void WieldedBy_IsWhatTheViewerSees()
    {
        var things = new Things(World, Sight.Standard);
        var orc = Orc(Bite);
        Assert.Null(things.WieldedBy(orc, _runa));

        var sword = Thing("a sword");
        orc.Equip(sword, EquipmentSlot.Wield);
        Blind(orc);
        Assert.Same(sword, things.WieldedBy(orc, _runa));

        Blind(_runa);
        Assert.Null(things.WieldedBy(orc, _runa));
    }

    private static void AssertPlaces(
        ThingsAround around, ObjectInstance[] carried, ObjectInstance[] worn, ObjectInstance[] onTheFloor)
    {
        Assert.Equal(carried, around.Carried);
        Assert.Equal(worn, around.Worn);
        Assert.Equal(onTheFloor, around.OnTheFloor);
    }

    private static IEnumerable<string> Names(IEnumerable<ObjectInstance> things) =>
        things.Select(thing => thing.Definition.ShortDescription);

    private ObjectInstance Thing(string shortDescription)
    {
        var id = ++_things;
        return new ObjectInstance(id, Item("Armor").Definition with { Id = id, ShortDescription = shortDescription });
    }

    private ObjectInstance Carry(ICombatant who, string shortDescription)
    {
        var thing = Thing(shortDescription);
        switch (who)
        {
            case PlayerState player:
                player.AddToInventory(thing);
                break;
            case MobInstance mob:
                mob.AddToInventory(thing);
                break;
        }

        return thing;
    }

    private ObjectInstance Wear(ICombatant who, string shortDescription)
    {
        var thing = Thing(shortDescription);
        switch (who)
        {
            case PlayerState player:
                player.Equip(thing, EquipmentSlot.FingerRight);
                break;
            case MobInstance mob:
                mob.Equip(thing, EquipmentSlot.FingerRight);
                break;
        }

        return thing;
    }

    private ObjectInstance OnTheFloor(string shortDescription)
    {
        var someone = new PlayerState(502, "Someone", Yard);
        var thing = Carry(someone, shortDescription);
        Assert.True(World.DropObject(someone, thing.InstanceId));
        return thing;
    }

    private static void Blind(ICombatant who) => who.AddAffect(new Affect
    {
        Source = AffectSource.File(1), Name = "Blindness", DurationHours = 5, InvocationLevel = 10, Flag = Blindness.Flag
    });

    private sealed class NobodySees(string shortDescription) : ISightRule
    {
        public bool CanSee(ICombatant viewer, ICombatant other) => true;

        public bool CanSee(ICombatant viewer, ObjectDefinition thing) => thing.ShortDescription != shortDescription;
    }
}

using EliteMud.Application.Characters;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Commands.Shared;

/// <summary>
/// Where things are for a character, all of them or only those they can see. What someone typed is a
/// <see cref="ThingName"/>, which looks through these.
/// </summary>
public sealed class Things(IWorldState world, Sight sight)
{
    /// <summary>All there is, whether they see it or not.</summary>
    public ThingsAround Around(ICombatant who) => new(who, world);

    /// <summary>Only what they can see, in the same places and the same order.</summary>
    public ThingsAround SeenBy(ICombatant who) => new(who, world, sight.Of(who));

    /// <summary>
    /// What to look through for a name that may be "all". That takes all there is, seen or not, and any other name, also
    /// "all.sword", only what they can see. Legacy: do_drop, do_wear and do_remove
    /// </summary>
    public ThingsAround Meant(ICombatant who, ThingName name) => name.Everything ? Around(who) : SeenBy(who);

    /// <summary>What someone wears that the viewer can see, slot by slot. Legacy: look_at_char, act.informative.c:518-541</summary>
    public IReadOnlyList<(EquipmentSlot Slot, ObjectInstance Thing)> WornBy(ICombatant who, ICombatant viewer)
    {
        var eyes = sight.Of(viewer);
        return who.Equipment.Where(worn => eyes.See(worn.Value.Definition)).OrderBy(worn => worn.Key)
            .Select(worn => (worn.Key, worn.Value)).ToList();
    }

    /// <summary>What someone wields, in one hand or both, if the viewer can see it; otherwise null.</summary>
    public ObjectInstance? WieldedBy(ICombatant who, ICombatant viewer) =>
        who.Wielded() is { } wielded && sight.Of(viewer).See(wielded.Definition) ? wielded : null;

    /// <summary>What a character calls a thing, for a row in a list. In a sentence it is $p.</summary>
    public string NameFor(ICombatant who, ObjectInstance thing) => sight.Of(who).Name(thing.Definition);
}

/// <summary>
/// The things around one character, place by place. Each is looked up when asked for, so ask again after something has
/// moved, and never keep them.
/// </summary>
public sealed class ThingsAround
{
    private readonly ICombatant _who;
    private readonly IWorldState _world;
    private readonly Eyes? _eyes;

    /// <param name="eyes">Leaves out what these don't see; null for all there is</param>
    internal ThingsAround(ICombatant who, IWorldState world, Eyes? eyes = null)
    {
        _who = who;
        _world = world;
        _eyes = eyes;
    }

    /// <summary>In their hands. What is inside a bag they carry isn't among them.</summary>
    public IReadOnlyList<ObjectInstance> Carried => Seen(_who.Inventory);

    /// <summary>Worn, wielded and held.</summary>
    public IReadOnlyList<ObjectInstance> Worn => Seen(_who.Equipment.Values.ToList());

    /// <summary>On the floor of the room they are in.</summary>
    public IReadOnlyList<ObjectInstance> OnTheFloor => Seen(_world.GetObjectsInRoom(_who.RoomId));

    private IReadOnlyList<ObjectInstance> Seen(IReadOnlyList<ObjectInstance> things) =>
        _eyes is null ? things : things.Where(thing => _eyes.See(thing.Definition)).ToList();
}

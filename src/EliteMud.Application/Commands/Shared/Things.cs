using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Commands.Shared;

/// <summary>Where things are for a character. What someone typed is a <see cref="ThingName"/>, which looks through these.</summary>
public sealed class Things(IWorldState world)
{
    public ThingsAround Around(ICombatant who) => new(who, world);
}

/// <summary>
/// The things around one character, place by place. Each is looked up when asked for, so ask again after something has
/// moved, and never keep them.
/// </summary>
public sealed class ThingsAround
{
    private readonly ICombatant _who;
    private readonly IWorldState _world;

    internal ThingsAround(ICombatant who, IWorldState world)
    {
        _who = who;
        _world = world;
    }

    /// <summary>In their hands. What is inside a bag they carry isn't among them.</summary>
    public IReadOnlyList<ObjectInstance> Carried => _who.Inventory;

    /// <summary>Worn, wielded and held.</summary>
    public IReadOnlyList<ObjectInstance> Worn => _who.Equipment.Values.ToList();

    /// <summary>On the floor of the room they are in.</summary>
    public IReadOnlyList<ObjectInstance> OnTheFloor => _world.GetObjectsInRoom(_who.RoomId);
}

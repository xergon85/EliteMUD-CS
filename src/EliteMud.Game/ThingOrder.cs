namespace EliteMud.Game;

/// <summary>
/// The order things lie in. A list shows them in it and "2.sword" counts in it, so it is decided when a thing is put
/// somewhere, and nobody turns it around afterwards.
/// </summary>
public static class ThingOrder
{
    /// <summary>
    /// In someone's hands or on a floor: just before the first that is the same, or else first of all. So the same things
    /// stay together, where they were. Legacy: bubble_obj_to_list() in handler.c:714
    /// </summary>
    public static void PutWithTheSame(this List<ObjectInstance> things, ObjectInstance thing)
    {
        var same = things.FindIndex(thing.IsTheSameAs);
        things.Insert(Math.Max(same, 0), thing);
    }

    /// <summary>In a bag or a corpse: first, whatever else is there. Legacy: obj_to_obj() in handler.c:1195</summary>
    public static void PutFirst(this List<ObjectInstance> things, ObjectInstance thing) => things.Insert(0, thing);

    /// <summary>Whether players can't tell them apart, so a list can say how many there are.</summary>
    public static bool IsTheSameAs(this ObjectInstance thing, ObjectInstance other) =>
        thing.Definition.Id == other.Definition.Id
        && thing.Definition.ShortDescription == other.Definition.ShortDescription;
}

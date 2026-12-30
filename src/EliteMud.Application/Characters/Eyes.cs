using EliteMud.Game;

namespace EliteMud.Application.Characters;

/// <summary>
/// What one reader sees, and what they call it (legacy CAN_SEE and PERS, and CAN_SEE_OBJ and OBJS for a thing, utils.h).
/// <see cref="Sight"/> makes them. They look when they are asked, so a reader who has been blinded since they were made
/// doesn't see.
/// </summary>
public sealed class Eyes
{
    private const string Someone = "someone";
    private const string Something = "something";

    private readonly IReadOnlyList<ISightRule> _rules;

    /// <summary>Someone they saw, or didn't see, earlier, which counts instead of what they see now.</summary>
    private readonly (ICombatant Who, bool Seen)? _earlier;

    internal Eyes(ICombatant reader, IReadOnlyList<ISightRule> rules, (ICombatant Who, bool Seen)? earlier = null) =>
        (Reader, _rules, _earlier) = (reader, rules, earlier);

    /// <summary>Whose eyes they are.</summary>
    public ICombatant Reader { get; }

    /// <summary>Whether the reader sees them; always themselves.</summary>
    public bool See(ICombatant other) =>
        other == Reader
        || (_earlier is { } earlier && earlier.Who == other
            ? earlier.Seen
            : _rules.All(rule => rule.CanSee(Reader, other)));

    /// <summary>What the reader calls them: "you", their name, or "someone".</summary>
    public string Name(ICombatant other) => other == Reader ? "you" : See(other) ? other.Name : Someone;

    /// <summary>Whether the reader sees the thing, also one in their own hands.</summary>
    public bool See(ObjectDefinition thing) => _rules.All(rule => rule.CanSee(Reader, thing));

    /// <summary>What the reader calls the thing: "a long sword", or "something".</summary>
    public string Name(ObjectDefinition thing) => See(thing) ? thing.ShortDescription : Something;

    /// <summary>The same eyes, for telling of something that has happened: whether the reader saw this one then.</summary>
    public Eyes AsWhen(ICombatant who, bool seen) => new(Reader, _rules, (who, seen));
}

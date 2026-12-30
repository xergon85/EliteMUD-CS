using EliteMud.Game;

namespace EliteMud.Application.Characters;

/// <summary>One reason someone can't see someone else, or a thing.</summary>
public interface ISightRule
{
    /// <summary>False if this reason keeps them from it.</summary>
    bool CanSee(ICombatant viewer, ICombatant other);

    /// <summary>The same for a thing, wherever it is.</summary>
    bool CanSee(ICombatant viewer, ObjectDefinition thing);
}

/// <summary>
/// The reasons one character can't see another, or a thing (legacy CAN_SEE and CAN_SEE_OBJ, utils.h), and the
/// <see cref="Eyes"/> that go by them. A new reason is one class and one line in <see cref="Standard"/>.
/// </summary>
public sealed class Sight(IReadOnlyList<ISightRule> inOrder)
{
    /// <summary>The game's reasons.</summary>
    public static Sight Standard { get; } = new([new NotBlind()]);

    public IReadOnlyList<ISightRule> InOrder { get; } = inOrder;

    /// <summary>The eyes of one reader, a player or a mob.</summary>
    public Eyes Of(ICombatant reader) => new(reader, InOrder);
}

public sealed class NotBlind : ISightRule
{
    public bool CanSee(ICombatant viewer, ICombatant other) => !Blindness.Is(viewer);

    public bool CanSee(ICombatant viewer, ObjectDefinition thing) => !Blindness.Is(viewer);
}

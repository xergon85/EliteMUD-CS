using EliteMud.Game;

namespace EliteMud.Application.Commands.Shared;

/// <summary>What a typed name turned out to mean. These are all the cases there are, so a command can switch on it.</summary>
public abstract record Target
{
    private Target()
    {
    }

    /// <summary>A player or a mob.</summary>
    public sealed record Character(ICombatant Who) : Target;

    /// <summary>An exit of the room, with or without a door.</summary>
    public sealed record Exit(ExitDefinition Definition) : Target;

    /// <summary>Nothing by that name, and what to tell the actor.</summary>
    public sealed record NotFound(string Why) : Target;
}

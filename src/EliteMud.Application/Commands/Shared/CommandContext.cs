using EliteMud.Application.Session;
using EliteMud.Application.Skills;
using EliteMud.Game;

namespace EliteMud.Application.Commands.Shared;

/// <summary>One command: the character who does it, what came after the verb, and how to answer.</summary>
public sealed class CommandContext
{
    private readonly ICharacterOutput _output;
    private readonly List<ICombatant> _looking = new();

    public CommandContext(ICombatant actor, string? argument, ActMessenger act, ICharacterOutput output)
    {
        Actor = actor;
        Argument = argument ?? string.Empty;
        Act = act;
        _output = output;
    }

    /// <summary>Who does it, a player or a mob. A mob is told nothing, so commands needn't check which it is.</summary>
    public ICombatant Actor { get; }

    /// <summary>The rest of the line after the verb; empty if there was none.</summary>
    public string Argument { get; }

    /// <summary>Messages to the room or a victim.</summary>
    public ActMessenger Act { get; }

    /// <summary>Who is to be shown their room when the command is done: the actor, or someone they made flee.</summary>
    public IReadOnlyList<ICombatant> LookingAfterwards => _looking;

    /// <summary>A line to the actor.</summary>
    public void Reply(string line) => _output.SendLine(Actor, line);

    /// <summary>Text to the actor as it is, without a line ending of its own.</summary>
    public void Send(string text) => _output.Send(Actor, text);

    /// <summary>Show the actor the room they are in, after everything the command says.</summary>
    public void LookAfterwards() => _looking.Add(Actor);

    /// <summary>What an attack reports, to the actor, the victim and the room.</summary>
    public void Show(IEnumerable<SkillMessage> messages)
    {
        foreach (var message in messages)
        {
            if (message is { Target: SkillMessageTarget.VictimLooks, Victim: ICombatant victim })
            {
                _looking.Add(victim);
            }
            else
            {
                Act.Send(Actor, message);
            }
        }
    }
}

using System.Text;
using EliteMud.Application.Session;
using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Commands.Shared;

/// <summary>
/// Sends an act message to those who see it, each worded for its viewer (legacy act() in comm.c). The actor can be
/// a player or a mob: the viewers are the players in the actor's room. The victim ($N) can be either too.
/// </summary>
public sealed class ActMessenger
{
    private readonly ActMessageService _format;
    private readonly IWorldState _world;
    private readonly ICharacterOutput _output;
    private readonly Random _random;

    public ActMessenger(ActMessageService format, IWorldState world, ICharacterOutput output, Random? random = null)
    {
        _format = format;
        _world = world;
        _output = output;
        _random = random ?? Random.Shared;
    }

    /// <summary>
    /// To whoever a combat result's message is meant for. <see cref="SkillMessageTarget.VictimLooks"/> is no act
    /// message: the caller shows the victim their room.
    /// </summary>
    public void Send(ICombatant actor, SkillMessage message)
    {
        switch (message.Target)
        {
            case SkillMessageTarget.Actor:
                ToChar(actor, message.Template, message.Victim);
                break;

            // Only a player victim has anyone to read it
            case SkillMessageTarget.Victim when message.Victim is ICombatant victim:
                ToVict(actor, message.Template, victim);
                break;

            case SkillMessageTarget.Room:
                ToRoom(actor, message.Template, message.Victim);
                break;

            case SkillMessageTarget.Others:
                ToNotVict(actor, message.Template, message.Victim);
                break;
        }
    }

    /// <summary>To the actor.</summary>
    public void ToChar(
        ICombatant actor, string message, object? victim = null, ObjectDefinition? obj = null, string? textArg = null)
    {
        if (actor is PlayerState player)
        {
            Show(player, message, actor, victim, obj, textArg);
        }
    }

    /// <summary>To the victim.</summary>
    public void ToVict(
        ICombatant actor, string message, ICombatant victim, ObjectDefinition? obj = null, string? textArg = null)
    {
        if (victim is PlayerState player)
        {
            Show(player, message, actor, victim, obj, textArg);
        }
    }

    /// <summary>To everyone in the actor's room, the actor included.</summary>
    public void ToRoom(
        ICombatant actor, string message, object? victim = null, ObjectDefinition? obj = null, string? textArg = null)
    {
        foreach (var viewer in ViewersOf(actor))
        {
            Show(viewer, message, actor, victim, obj, textArg);
        }
    }

    /// <summary>To everyone in the actor's room but the actor.</summary>
    public void ToNotChar(
        ICombatant actor, string message, object? victim = null, ObjectDefinition? obj = null, string? textArg = null)
    {
        foreach (var viewer in ViewersOf(actor).Where(viewer => viewer != actor))
        {
            Show(viewer, message, actor, victim, obj, textArg);
        }
    }

    /// <summary>To everyone in the actor's room but the actor and the victim.</summary>
    public void ToNotVict(
        ICombatant actor, string message, object? victim = null, ObjectDefinition? obj = null, string? textArg = null)
    {
        foreach (var viewer in ViewersOf(actor).Where(viewer => viewer != actor && viewer != victim))
        {
            Show(viewer, message, actor, victim, obj, textArg);
        }
    }

    /// <summary>A line as it is, without substitutions, to everyone in the actor's room but the actor.</summary>
    public void BroadcastToRoom(ICombatant actor, string line)
    {
        foreach (var viewer in ViewersOf(actor).Where(viewer => viewer != actor))
        {
            _output.SendLine(viewer, line);
        }
    }

    /// <summary>A line as it is, to everyone in any room (legacy send_to_room).</summary>
    public void BroadcastToRoom(int roomId, string line)
    {
        foreach (var viewer in _world.Population.PlayersIn(roomId))
        {
            _output.SendLine(viewer, line);
        }
    }

    private IReadOnlyList<PlayerState> ViewersOf(ICombatant actor) => _world.Population.PlayersIn(actor.RoomId);

    private void Show(
        PlayerState viewer, string message, ICombatant actor, object? victim, ObjectDefinition? obj, string? textArg) =>
        _output.Send(viewer, _format.FormatMessage(Choose(message), viewer, actor, victim, obj, textArg));

    /// <summary>
    /// Legacy act()'s random choice (comm.c:1535): "{utters^mumbles^recites}" becomes one of the three, picked for each
    /// viewer, and a choice may hold another. Braces without a "^" in them, or never closed, stay as text.
    /// </summary>
    private string Choose(string message)
    {
        if (!message.Contains('{'))
        {
            return message;
        }

        var chosen = new StringBuilder();
        var at = 0;
        while (at < message.Length)
        {
            if (message[at] == '{' && ChoicesAt(message, at) is { } choice)
            {
                chosen.Append(Choose(choice.Choices[_random.Next(choice.Choices.Count)]));
                at = choice.Close + 1;
            }
            else
            {
                chosen.Append(message[at++]);
            }
        }

        return chosen.ToString();
    }

    /// <summary>The choices between the brace at <paramref name="open"/> and the one that closes it, or null.</summary>
    private static (List<string> Choices, int Close)? ChoicesAt(string message, int open)
    {
        var choices = new List<string>();
        var (depth, start) = (0, open + 1);
        for (var at = open; at < message.Length; at++)
        {
            switch (message[at])
            {
                case '{':
                    depth++;
                    break;

                case '^' when depth == 1:
                    choices.Add(message[start..at]);
                    start = at + 1;
                    break;

                case '}':
                    if (--depth == 0)
                    {
                        choices.Add(message[start..at]);
                        return choices.Count > 1 ? (choices, at) : null;
                    }

                    break;
            }
        }

        return null;
    }
}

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
    public void Send(ICombatant actor, SkillMessage message) => Send(actor, message, actor.RoomId);

    /// <summary>
    /// The same, where the room is the one it happened in: someone who died of it has left it by now.
    /// </summary>
    public void Send(ICombatant actor, SkillMessage message, int roomId)
    {
        switch (message.Target)
        {
            case SkillMessageTarget.Actor:
                ToChar(actor, message.Template, message.Victim, message.Object, message.Text);
                break;

            // Only a player victim has anyone to read it
            case SkillMessageTarget.Victim when message.Victim is ICombatant victim:
                ToVict(actor, message.Template, victim, message.Object, message.Text);
                break;

            case SkillMessageTarget.Room:
                ShowEach(_world.Population.PlayersIn(roomId),
                    message.Template, actor, message.Victim, message.Object, message.Text);
                break;

            case SkillMessageTarget.Others:
                ShowEach(AllBut(actor, message.Victim, roomId),
                    message.Template, actor, message.Victim, message.Object, message.Text);
                break;

            case SkillMessageTarget.NextDoor:
                ShowEach(NextDoorTo(roomId).Where(viewer => viewer != message.Victim),
                    message.Template, actor, message.Victim, message.Object, message.Text);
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
        ICombatant actor, string message, object? victim = null, ObjectDefinition? obj = null, string? textArg = null) =>
        ShowEach(ViewersOf(actor), message, actor, victim, obj, textArg);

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
        ICombatant actor, string message, object? victim = null, ObjectDefinition? obj = null, string? textArg = null) =>
        ShowEach(AllBut(actor, victim, actor.RoomId), message, actor, victim, obj, textArg);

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

    private IEnumerable<PlayerState> AllBut(ICombatant actor, object? victim, int roomId) =>
        _world.Population.PlayersIn(roomId).Where(viewer => viewer != actor && viewer != victim);

    /// <summary>
    /// The players in each room an open exit leads to (legacy CAN_GO), so twice when two exits lead to the same. Nobody is
    /// in a room that doesn't exist.
    /// </summary>
    private IEnumerable<PlayerState> NextDoorTo(int roomId) =>
        _world.World.Rooms.TryGetValue(roomId, out var room)
            ? room.Exits
                .Where(exit => !_world.IsExitClosed(roomId, exit.Direction))
                .SelectMany(exit => _world.Population.PlayersIn(exit.TargetRoomId))
            : [];

    private void ShowEach(
        IEnumerable<PlayerState> viewers, string message, ICombatant actor, object? victim, ObjectDefinition? obj,
        string? textArg)
    {
        foreach (var viewer in viewers)
        {
            Show(viewer, message, actor, victim, obj, textArg);
        }
    }

    private void Show(
        PlayerState viewer, string message, ICombatant actor, object? victim, ObjectDefinition? obj, string? textArg) =>
        _output.Send(viewer, _format.FormatMessage(Choose(message), viewer, actor, victim, obj, textArg));

    /// <summary>
    /// Legacy act()'s random choice (comm.c:1535-1638): "{utters^mumbles^recites}" becomes one of the three, picked for
    /// each viewer, and a choice may hold another. As in legacy, braces without a "^" are a choice of one, braces never
    /// closed run to the end, a "^" outside braces cuts off the rest of the line, and a lone "}" is left out.
    /// </summary>
    private string Choose(string message)
    {
        if (message.IndexOfAny(['{', '^', '}']) < 0)
        {
            return message;
        }

        var chosen = new StringBuilder();
        var at = 0;
        while (at < message.Length)
        {
            switch (message[at])
            {
                case '{':
                    at = ChoiceStart(message, at, _random.Next(ChoiceCount(message, at)));
                    break;

                case '^' or '}':
                    at = AfterChoices(message, at);
                    break;

                default:
                    chosen.Append(message[at++]);
                    break;
            }
        }

        return chosen.ToString();
    }

    /// <summary>How many choices the braces at <paramref name="open"/> hold (legacy arss_counter).</summary>
    private static int ChoiceCount(string message, int open)
    {
        var (count, depth) = (1, 0);
        for (var at = open; at < message.Length; at++)
        {
            switch (message[at])
            {
                case '{':
                    depth++;
                    break;
                case '^' when depth == 1:
                    count++;
                    break;
                case '}':
                    depth--;
                    break;
            }

            if (depth == 0)
            {
                break;
            }
        }

        return count;
    }

    /// <summary>
    /// Where choice <paramref name="choice"/>, counted from 0, of the braces at <paramref name="open"/> starts (legacy
    /// arss_forward).
    /// </summary>
    private static int ChoiceStart(string message, int open, int choice)
    {
        var (left, depth, at) = (choice + 1, 0, open);
        while (at < message.Length && left > 0)
        {
            switch (message[at])
            {
                case '{':
                    if (++depth == 1)
                    {
                        left--;
                    }

                    break;
                case '^' when depth == 1:
                    left--;
                    break;
                case '}':
                    depth--;
                    break;
            }

            at++;
        }

        return at;
    }

    /// <summary>
    /// Just past the "}" that closes the choice <paramref name="from"/> is in, or the end (legacy arss_findend).
    /// </summary>
    private static int AfterChoices(string message, int from)
    {
        var (depth, at) = (0, from);
        while (at < message.Length && depth >= 0)
        {
            depth += message[at] switch { '{' => 1, '}' => -1, _ => 0 };
            at++;
        }

        return at;
    }
}

using System.Text;
using EliteMud.Application.Characters;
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
    private readonly Sight _sight;
    private readonly Random _random;

    public ActMessenger(
        ActMessageService format, IWorldState world, ICharacterOutput output, Sight sight, Random? random = null)
    {
        _format = format;
        _world = world;
        _output = output;
        _sight = sight;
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
        IEnumerable<PlayerState> viewers = message.Target switch
        {
            SkillMessageTarget.Actor => IfPlayer(actor),
            SkillMessageTarget.Victim => IfPlayer(message.Victim),
            SkillMessageTarget.Room => _world.Population.PlayersIn(roomId),
            SkillMessageTarget.Others => AllBut(actor, message.Victim, roomId),
            SkillMessageTarget.NextDoor => NextDoorTo(roomId).Where(viewer => viewer != message.Victim),
            _ => []
        };
        foreach (var viewer in viewers)
        {
            var eyes = _sight.Of(viewer);
            if (message.OnlySeen && !eyes.See(FirstNamed(actor, message)))
            {
                continue;
            }

            _output.Send(viewer, _format.FormatMessage(
                Choose(message.Template), message.SawActor is { } saw ? eyes.AsWhen(actor, saw) : eyes, actor,
                message.Victim, message.Object, message.Text, message.VictimObject));
        }
    }

    /// <summary>What a command answers: to the actor, and to those in the room who see them if it has a line for those.</summary>
    public void Reply(ICombatant actor, Answer answer)
    {
        ShowEach(IfPlayer(actor), answer.Text, actor, null, answer.Thing, answer.Typed, answer.Other);
        if (answer.RoomSees is { } seen)
        {
            ShowEach(
                ThoseWhoSee(actor, ButTheActor(ViewersOf(actor), actor)), seen, actor, null, answer.Thing, answer.Typed,
                answer.Other);
        }
    }

    /// <summary>To the actor.</summary>
    public void ToChar(ICombatant actor, string message, object? victim = null, string? textArg = null) =>
        ShowEach(IfPlayer(actor), message, actor, victim, null, textArg);

    /// <summary>To the actor, about a thing ($p), and maybe another ($P).</summary>
    public void ToChar(
        ICombatant actor, string message, ObjectDefinition thing, ObjectDefinition? other = null, string? textArg = null) =>
        ShowEach(IfPlayer(actor), message, actor, null, thing, textArg, other);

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

    /// <summary>To everyone in the actor's room but the actor, if they can see the actor.</summary>
    public void RoomSees(ICombatant actor, string message, object? victim = null, string? textArg = null) =>
        ShowEach(ThoseWhoSee(actor, ButTheActor(ViewersOf(actor), actor)), message, actor, victim, null, textArg);

    /// <summary>The same, about a thing ($p), and maybe another ($P).</summary>
    public void RoomSees(
        ICombatant actor, string message, ObjectDefinition thing, ObjectDefinition? other = null, string? textArg = null) =>
        ShowEach(
            ThoseWhoSee(actor, ButTheActor(ViewersOf(actor), actor)), message, actor, null, thing, textArg, other);

    /// <summary>To everyone in the actor's room but the actor. Whoever can't see the actor reads of "someone".</summary>
    public void RoomIsTold(ICombatant actor, string message, object? victim = null, string? textArg = null) =>
        ShowEach(ButTheActor(ViewersOf(actor), actor), message, actor, victim, null, textArg);

    /// <summary>The same, about a thing ($p), and maybe another ($P).</summary>
    public void RoomIsTold(
        ICombatant actor, string message, ObjectDefinition thing, ObjectDefinition? other = null, string? textArg = null) =>
        ShowEach(ButTheActor(ViewersOf(actor), actor), message, actor, null, thing, textArg, other);

    /// <summary>To everyone in a room, about a thing ($p) that nobody did anything to.</summary>
    public void EveryoneIsTold(int roomId, string message, ObjectDefinition thing) =>
        ShowEach(_world.Population.PlayersIn(roomId), message, null, null, thing, null);

    /// <summary>To everyone in the actor's room but the actor and the victim.</summary>
    public void ToNotVict(
        ICombatant actor, string message, object? victim = null, ObjectDefinition? obj = null, string? textArg = null) =>
        ShowEach(AllBut(actor, victim, actor.RoomId), message, actor, victim, obj, textArg);

    /// <summary>To these players, wherever they are, but not the actor. Whoever can't see the actor reads of "someone".</summary>
    /// <param name="textArg">What $t stands for, shown as it is, such as what a player typed</param>
    public void AreTold(
        IEnumerable<PlayerState> viewers, ICombatant actor, string message, string? textArg = null) =>
        ShowEach(ButTheActor(viewers, actor), message, actor, null, null, textArg);

    /// <summary>A line as it is, to everyone in any room (legacy send_to_room).</summary>
    public void BroadcastToRoom(int roomId, string line)
    {
        foreach (var viewer in _world.Population.PlayersIn(roomId))
        {
            _output.SendLine(viewer, line);
        }
    }

    /// <summary>Themselves, or nobody for a mob, which has no one to read it.</summary>
    private static PlayerState[] IfPlayer(object? who) => who is PlayerState player ? [player] : [];

    private IReadOnlyList<PlayerState> ViewersOf(ICombatant actor) => _world.Population.PlayersIn(actor.RoomId);

    private static IEnumerable<PlayerState> ButTheActor(IEnumerable<PlayerState> viewers, ICombatant actor) =>
        viewers.Where(viewer => viewer != actor);

    private IEnumerable<PlayerState> ThoseWhoSee(ICombatant who, IEnumerable<PlayerState> viewers) =>
        viewers.Where(viewer => _sight.Of(viewer).See(who));

    /// <summary>Whom a line that is only seen is about: the first it names, $n or $N, or the actor if it names nobody.</summary>
    private static ICombatant FirstNamed(ICombatant actor, SkillMessage message)
    {
        var victimAt = message.Template.IndexOf("$N", StringComparison.Ordinal);
        var actorAt = message.Template.IndexOf("$n", StringComparison.Ordinal);
        return victimAt >= 0 && (actorAt < 0 || victimAt < actorAt) && message.Victim is ICombatant victim
            ? victim
            : actor;
    }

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
        IEnumerable<PlayerState> viewers, string message, ICombatant? actor, object? victim, ObjectDefinition? obj,
        string? textArg, ObjectDefinition? other = null)
    {
        foreach (var viewer in viewers)
        {
            Show(viewer, message, actor, victim, obj, textArg, other);
        }
    }

    private void Show(
        PlayerState viewer, string message, ICombatant? actor, object? victim, ObjectDefinition? obj, string? textArg,
        ObjectDefinition? other = null) =>
        _output.Send(viewer, _format.FormatMessage(
            Choose(message), _sight.Of(viewer), actor, victim, obj, textArg, other));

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

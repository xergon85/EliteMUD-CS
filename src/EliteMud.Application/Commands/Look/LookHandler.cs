using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Progression;
using EliteMud.Application.Session;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Commands.Look;

public sealed class LookHandler
{
    /// <summary>After the name and title of a player without a connection (act.informative.c:417-418).</summary>
    private const string Linkless = " (#Rlinkless#N)";

    /// <summary>All that a blind player sees, whatever they look at.</summary>
    public const string Blinded = "You can see - nothing, you're blinded!";

    private readonly RulesContent _rules;
    private readonly IWorldState _worldState;
    private readonly Things _things;
    private readonly ICharacterOutput _output;

    public LookHandler(IWorldState worldState, Things things, RulesContent rules, ICharacterOutput output)
    {
        _worldState = worldState;
        _things = things;
        _rules = rules;
        _output = output;
    }

    // Everyone else in the player's room, newest first as legacy lists them
    private IEnumerable<PlayerState> OthersInRoom(PlayerState player) =>
        _worldState.Population.PlayersIn(player.RoomId).Where(other => other != player);

    public RoomView Handle(PlayerState player)
    {
        var room = _worldState.World.GetRoom(player.RoomId);
        var mobs = _worldState.Population.MobsIn(room.Id);
        var mobLines = new List<string>();
        foreach (var mob in mobs)
        {
            var line = string.IsNullOrWhiteSpace(mob.Definition.LongDescription)
                ? mob.Definition.ShortDescription
                : mob.Definition.LongDescription;

            // Trim all whitespace and newlines
            line = line.Trim();

            if (!string.IsNullOrWhiteSpace(line))
            {
                // Add yellow color for NPCs (legacy: #Y...#N)
                mobLines.Add($"#Y{line}#N");
            }
        }

        var objectLines = new List<string>();
        foreach (var obj in _things.SeenBy(player).OnTheFloor)
        {
            var line = string.IsNullOrWhiteSpace(obj.Definition.LongDescription)
                ? obj.Definition.ShortDescription
                : obj.Definition.LongDescription;

            // Trim all whitespace and newlines
            line = line?.Trim();

            if (!string.IsNullOrWhiteSpace(line))
            {
                // Add green color for objects (legacy: #G...#N)
                objectLines.Add($"#G{line}#N");
            }
        }

        // Get other players in the room (exclude self)
        var playerLines = new List<string>();
        foreach (var otherPlayer in OthersInRoom(player))
        {
            // Legacy list_char_to_char: "#CName#N title is standing here." (positions other than standing: not yet)
            var title = PlayerProgression.DisplayTitle(otherPlayer, _rules);
            var name = string.IsNullOrEmpty(title) ? $"#C{otherPlayer.Name}#N" : $"#C{otherPlayer.Name}#N {title}";
            var linkless = _output.IsConnected(otherPlayer) ? string.Empty : Linkless;
            playerLines.Add($"{name}{linkless} is standing here.");
        }

        return new RoomView(room.Name, room.Description, mobLines, objectLines, playerLines, BuildExitLine(room, player.RoomId));
    }

    public string HandleLookAt(PlayerState player, string target)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            return "Look at what?";
        }

        var room = _worldState.World.GetRoom(player.RoomId);

        if (FindPlayer(player, target) is { } otherPlayer)
        {
            return FormatPlayerDescription(otherPlayer, player);
        }

        // Then a thing
        if (FindThing(player, target) is { } thing)
        {
            return thing.Definition.Description.Trim();
        }

        // Try to find mob in room using indexed targeting (e.g., "look 2.guard")
        // Legacy: handler.c:1481-1501 (get_char_room_vis with get_number)
        var mobs = _worldState.Population.MobsIn(room.Id);
        var mob = TargetParser.FindMob(mobs, target);
        if (mob != null)
        {
            return FormatMobDescription(mob, player);
        }

        return "You don't see that here.";
    }

    private static bool MatchesTarget(PlayerState player, string target)
    {
        var targetLower = target.ToLowerInvariant();

        // Check if target matches player name (case-insensitive)
        return player.Name.ToLowerInvariant().StartsWith(targetLower);
    }

    /// <summary>
    /// What someone reads when they look inside a container, a line each.
    /// Legacy: act.informative.c:749-786
    /// </summary>
    public IReadOnlyList<string> LookIn(PlayerState player, string target)
    {
        if (FindThing(player, target) is not { } thing)
        {
            return [$"You don't see {Article.Before(target)} {target} here."];
        }

        return IsContainer(thing) ? Inside(player, thing) : ["That is not a container."];
    }

    /// <summary>
    /// Looking at something, and inside it if it is a container.
    /// Legacy: do_examine() in act.informative.c:984-1013
    /// </summary>
    public IReadOnlyList<string> Examine(PlayerState player, string target)
    {
        var seen = HandleLookAt(player, target);
        return FindPlayer(player, target) is null && FindThing(player, target) is { } thing && IsContainer(thing)
            ? [seen, "When you look inside, you see:", .. Inside(player, thing)]
            : [seen];
    }

    /// <summary>Another player in the room. Legacy has no "2.player" for players</summary>
    private PlayerState? FindPlayer(PlayerState player, string target) =>
        string.IsNullOrWhiteSpace(target) ? null : OthersInRoom(player).FirstOrDefault(other => MatchesTarget(other, target));

    /// <summary>Carried before the floor. Legacy: generic_find() checks inventory before room</summary>
    private ObjectInstance? FindThing(PlayerState player, string target)
    {
        var around = _things.SeenBy(player);
        return ThingName.Parse(target)?.OneIn(around.Carried, around.OnTheFloor);
    }

    private static bool IsContainer(ObjectInstance thing) =>
        thing.Definition.Type.Equals("container", StringComparison.OrdinalIgnoreCase);

    private IReadOnlyList<string> Inside(PlayerState player, ObjectInstance container)
    {
        // A corpse always shows its contents
        if (container.IsClosed && container.Definition.Details?.Container is not { CorpseType: > 0 })
        {
            return ["It is closed."];
        }

        var where = _things.SeenBy(player).Carried.Contains(container) ? "carried" : "here";
        IReadOnlyList<string> contents = container.Contents.Count == 0
            ? ["      Nothing."]
            : ObjectFormatter.FormatObjectList(container.Contents);
        return [$"{ThingName.FirstKeywordOf(container)} ({where}) :", .. contents];
    }

    private string FormatMobDescription(MobInstance mob, PlayerState viewer)
    {
        var description = mob.Definition.Description;
        var result = description.Trim();

        // Show the equipped items the viewer sees
        var worn = WornRows(mob, viewer);
        if (worn.Count > 0)
        {
            result += "\n\n" + TextCleaner.Capitalize($"{mob.Definition.ShortDescription} is using:");
            foreach (var row in worn)
            {
                result += $"\n{row}";
            }
        }

        return result;
    }

    /// <summary>A row for each thing they wear that the viewer sees. The others aren't mentioned.</summary>
    private List<string> WornRows(ICombatant who, PlayerState viewer) => _things.WornBy(who, viewer)
        .Select(worn => $"  <{FormatSlot(worn.Slot)}> {_things.NameFor(viewer, worn.Thing)}").ToList();

    private string FormatPlayerDescription(PlayerState player, PlayerState viewer)
    {
        var result = new System.Text.StringBuilder();

        // Show player's custom description if set, otherwise default message
        if (!string.IsNullOrWhiteSpace(player.Description))
        {
            result.AppendLine(player.Description.Trim());
        }
        else
        {
            result.AppendLine("You see nothing special about them.");
        }

        // Show health condition (legacy: diag_char_to_char)
        var healthCondition = GetHealthCondition(player);
        result.AppendLine();
        result.Append(player.Name);
        result.Append(" the ");
        result.Append(_rules.RaceName(player.Race));
        result.Append(healthCondition);

        // Show the equipped items the viewer sees, if any
        var worn = WornRows(player, viewer);
        if (worn.Count > 0)
        {
            result.AppendLine();
            result.AppendLine();
            result.Append(player.Name);
            result.Append(" is using:");

            foreach (var row in worn)
            {
                result.AppendLine();
                result.Append(row);
            }
        }

        return result.ToString();
    }

    private static string GetHealthCondition(PlayerState player)
    {
        // Legacy formula: cond = (8 * current_hp) / max_hp
        // Returns conditions: excellent, few scratches, small wounds, quite wounded, nasty wounds, pretty hurt, awful, near death
        if (player.MaxHitPoints <= 0)
            return " is in unknown condition.";

        var cond = (8 * player.HitPoints) / player.MaxHitPoints;

        if (cond > 8) cond = 8;
        if (cond < 0) cond = 0;

        return cond switch
        {
            8 => " is in excellent condition.",
            7 => " has a few scratches.",
            6 => " has some small wounds and bruises.",
            5 => " has quite a few wounds.",
            4 => " has some big nasty wounds and scratches.",
            3 => " looks pretty hurt.",
            2 => " is in awful condition.",
            1 => " is near death.",
            0 => " is bleeding to death.",
            _ => " is in unknown condition."
        };
    }

    private static string FormatSlot(EquipmentSlot slot)
    {
        return slot switch
        {
            EquipmentSlot.Light => "used as light",
            EquipmentSlot.FingerRight => "worn on right finger",
            EquipmentSlot.FingerLeft => "worn on left finger",
            EquipmentSlot.Neck1 => "worn around neck",
            EquipmentSlot.Neck2 => "worn around neck",
            EquipmentSlot.Body => "worn on body",
            EquipmentSlot.Head => "worn on head",
            EquipmentSlot.Legs => "worn on legs",
            EquipmentSlot.Feet => "worn on feet",
            EquipmentSlot.Hands => "worn on hands",
            EquipmentSlot.Arms => "worn on arms",
            EquipmentSlot.Shield => "worn as shield",
            EquipmentSlot.About => "worn about body",
            EquipmentSlot.Waist => "worn about waist",
            EquipmentSlot.WristRight => "worn on right wrist",
            EquipmentSlot.WristLeft => "worn on left wrist",
            EquipmentSlot.Wield => "wielded",
            EquipmentSlot.Hold => "held",
            EquipmentSlot.Wield2 => "dual wielded",
            EquipmentSlot.BothHands => "held in both hands",
            _ => "worn"
        };
    }

    private string BuildExitLine(RoomDefinition room, int currentRoomId)
    {
        if (room.Exits.Count == 0)
        {
            return "[Exits: #CNone!#N]";
        }

        var names = new List<string>(room.Exits.Count);
        foreach (var exit in room.Exits)
        {
            // Skip exits to NOWHERE or invalid rooms
            // Legacy: act.informative.c:926 checks to_room != NOWHERE
            if (exit.TargetRoomId < 0 || !_worldState.World.Rooms.ContainsKey(exit.TargetRoomId))
            {
                continue;
            }

            // Skip closed exits, doors or not (legacy: act.informative.c:927)
            if (_worldState.IsExitClosed(currentRoomId, exit.Direction))
            {
                continue;
            }

            // Use single-letter abbreviations matching legacy (n/e/s/w/u/d)
            var dir = exit.Direction.ToString().ToLowerInvariant();
            names.Add(dir.Substring(0, 1));
        }

        // If no visible exits after filtering, show "None!"
        if (names.Count == 0)
        {
            return "[Exits: #CNone!#N]";
        }

        // Legacy format: [Exits: #C{exits}#N]
        return $"[Exits: #C{string.Join("", names)}#N]";
    }
}

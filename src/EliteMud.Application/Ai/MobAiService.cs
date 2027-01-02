using EliteMud.Application.Characters;
using EliteMud.Application.Combat;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Ai;

/// <summary>
/// Handles mob AI behaviors based on legacy mobile_activity() from mobact.c.
/// Implements hybrid C#/Lua approach:
/// - Core behaviors (aggro, wander, memory) in C#
/// - Lua hooks for custom mob-specific overrides
/// 
/// Processing order per tick (matches legacy mobact.c:101-273):
/// 1. Check if awake and not fighting
/// 2. Scavenger behavior
/// 3. Tracking (follow path)
/// 4. Random wandering
/// 5. Sentinel return home
/// 6. Aggressive behavior
/// 7. Memory/hunting behavior
/// </summary>
public class MobAiService
{
    private readonly IScriptEngine _scriptEngine;
    private readonly PathfindingService _pathfinding;
    private readonly AttackStarter _attackStarter;
    private readonly TriggerOrBlow _triggerOrBlow;
    private readonly Visible _visible;
    private readonly Things _things;
    private readonly CarryLimits _limits;
    private readonly ActMessenger _act;
    private readonly Random _random;

    /// <param name="random">Random source; tests can pass a fixed one. Defaults to a new Random.</param>
    public MobAiService(
        IScriptEngine scriptEngine, PathfindingService pathfinding, AttackStarter attackStarter,
        TriggerOrBlow triggerOrBlow, Visible visible, Things things, CarryLimits limits, ActMessenger act,
        Random? random = null)
    {
        _scriptEngine = scriptEngine;
        _pathfinding = pathfinding;
        _attackStarter = attackStarter;
        _triggerOrBlow = triggerOrBlow;
        _visible = visible;
        _things = things;
        _limits = limits;
        _act = act;
        _random = random ?? new Random();
    }

    /// <summary>
    /// Process AI for a single mob.
    /// Called every PULSE_VIOLENCE (2 seconds) or on a separate PULSE_MOBILE tick.
    /// Legacy: mobile_activity() in mobact.c:101-273
    /// </summary>
    /// <param name="show">Shows what the mob's attack did, if it attacks</param>
    public async Task ProcessMobTickAsync(
        MobInstance mob,
        int roomId,
        IWorldState worldState,
        ShowMessages show)
    {
        // Legacy: Skip if mob not in valid room or is switched
        if (roomId < 0)
        {
            return;
        }

        // Lua hook: OnMobTick - allows complete override of mob behavior
        // If script returns true, skip default AI
        var luaOverride = TryInvokeLuaHook(mob, roomId, worldState);
        if (luaOverride)
        {
            return;
        }

        // Only process AI if awake and not fighting
        // Legacy: mobact.c:144
        if (!IsAwake(mob) || mob.Fighting != null)
        {
            return;
        }

        // 1. Scavenger behavior (pick up valuable items)
        if (mob.Definition.ParsedFlags.HasFlag(MobFlags.Scavenger))
        {
            ProcessScavenger(mob, roomId, worldState);
        }

        // 2. Tracking (follow pre-computed path)
        if (mob.TrackingPath != null && mob.TrackingPath.Count > 0)
        {
            ProcessTracking(mob, roomId, worldState);
            return; // Don't wander if tracking
        }

        // 3. Random wandering (or sentinel return home)
        if (mob.Definition.ParsedFlags.HasFlag(MobFlags.Sentinel))
        {
            ProcessSentinelReturnHome(mob, roomId, worldState);
        }
        else
        {
            ProcessWandering(mob, roomId, worldState);
        }

        // 4. Aggressive behavior (attack players on sight)
        if (mob.Definition.ParsedFlags.HasFlag(MobFlags.Aggressive)
            && await ProcessAggressiveAsync(mob, roomId, show))
        {
            return; // One attack is enough, also when its victim is dead or gone by now
        }

        // 5. Memory behavior (hunt down attackers)
        if (mob.Definition.ParsedFlags.HasFlag(MobFlags.Memory) && mob.Memory.Count > 0)
        {
            await ProcessMemoryAsync(mob, roomId, worldState, show);
        }
    }

    // ===== Private Helper Methods =====

    /// <summary>What everyone in the room reads before the blow (legacy mobile_activity(), mobact.c:218-262).</summary>
    private static SkillResult AfterRecognizing(Attack attack, SkillResult hit)
    {
        const string line = "'Hey!  You're the fiend that attacked me!!!', exclaims $n.";
        return hit with
        {
            Messages = [.. attack.Messages(toAttacker: line, toVictim: line, toOthers: line), .. hit.Messages]
        };
    }

    private bool IsAwake(MobInstance mob)
    {
        // Legacy: AWAKE(ch) macro checks position >= POS_SLEEPING
        return mob.Position >= Position.Sleeping;
    }

    /// <summary>
    /// Try to invoke Lua OnMobTick hook.
    /// Returns true if script handled the tick (skip default AI).
    /// </summary>
    private bool TryInvokeLuaHook(
        MobInstance mob,
        int roomId,
        IWorldState worldState)
    {
        // TODO: Implement Lua hook invocation
        // For now, return false (always use default AI)
        return false;
    }

    private void ProcessScavenger(MobInstance mob, int roomId, IWorldState worldState)
    {
        // Legacy: mobact.c:145-163
        // 1 in 11 chance per tick (~9%)
        if (_random.Next(0, 11) != 0)
        {
            return;
        }

        // Only what it sees. Legacy: MOB_CAN_GET_OBJ in utils.h:387
        var objectsInRoom = _things.SeenBy(mob).OnTheFloor;
        if (objectsInRoom.Count == 0)
        {
            return;
        }

        // Find most valuable object mob can pick up
        ObjectInstance? bestObject = null;
        int maxCost = 1;

        foreach (var obj in objectsInRoom)
        {
            if (obj.Definition.Cost > maxCost && CanCollect(mob, obj))
            {
                bestObject = obj;
                maxCost = obj.Definition.Cost;
            }
        }

        if (bestObject != null && worldState.TakeObjectForMob(mob, bestObject.InstanceId, roomId))
        {
            _act.RoomIsTold(mob, "$n gets $p.", bestObject.Definition);
        }
    }

    /// <summary>
    /// What can be taken and the mob has room for, and no corpse, nor anything else that is "no sweep". Legacy:
    /// MOB_CAN_GET_OBJ in utils.h:387
    /// </summary>
    private bool CanCollect(MobInstance mob, ObjectInstance thing) =>
        thing.Definition.CanBeTaken
        && !thing.Definition.Flags.Contains("NoSweep", StringComparer.OrdinalIgnoreCase)
        && !_limits.HandsAreFull(mob)
        && !_limits.IsTooHeavy(mob, thing);

    private void ProcessTracking(MobInstance mob, int roomId, IWorldState worldState)
    {
        // Legacy: mobact.c:166-176
        if (mob.TrackingPath == null || mob.TrackingPath.Count == 0)
        {
            return;
        }

        // Wake up if sleeping
        if (mob.Position < Position.Standing)
        {
            mob.Position = Position.Standing;
        }

        // Get next room ID from path (path contains room IDs, not directions)
        var nextRoomId = mob.TrackingPath.Dequeue();

        // Validate target room exists
        if (!worldState.World.Rooms.ContainsKey(nextRoomId))
        {
            // Path is invalid, clear it
            mob.TrackingPath = null;
            return;
        }

        // TODO: Check if target room has NO_MOB flag
        
        // Move mob to next room
        worldState.Population.Move(mob, nextRoomId);
        // TODO: Send act() message about mob leaving/entering

        // If path is complete, clear it
        if (mob.TrackingPath != null && mob.TrackingPath.Count == 0)
        {
            mob.TrackingPath = null;
        }
    }

    private void ProcessWandering(MobInstance mob, int roomId, IWorldState worldState)
    {
        // Legacy: mobact.c:177-194
        
        // Only wander if standing
        if (mob.Position != Position.Standing)
        {
            return;
        }

        // Random number 0-45, only move if < 6 (6 directions)
        // This gives ~13% chance to move each tick
        int roll = _random.Next(0, 46);
        if (roll >= 6) // NUM_OF_DIRS
        {
            return;
        }

        Direction direction = (Direction)roll; // 0-5 maps to North, East, South, West, Up, Down

        // Anti-bounce: don't immediately go back the way we came
        if (mob.LastDirection == roll)
        {
            mob.LastDirection = -1; // Reset but don't move
            return;
        }

        // Get current room
        if (!worldState.World.Rooms.TryGetValue(roomId, out var currentRoom))
        {
            return;
        }

        // Find exit in chosen direction
        var exit = currentRoom.Exits.FirstOrDefault(e => e.Direction == direction);
        if (exit == null)
        {
            return; // No exit in this direction
        }

        // Mobs can't wander through closed exits (legacy: do_simple_move checks EX_CLOSED)
        if (worldState.IsExitClosed(roomId, direction))
        {
            return;
        }

        var targetRoomId = exit.TargetRoomId;

        // Validate target room exists
        if (!worldState.World.Rooms.TryGetValue(targetRoomId, out var targetRoom))
        {
            return;
        }

        // Check if target room has NO_MOB or DEATH flags
        // Legacy: mobact.c:186-187
        if (targetRoom.Flags.HasFlag(RoomFlags.NoMob) || targetRoom.Flags.HasFlag(RoomFlags.Death))
        {
            return; // Don't wander into dangerous or restricted rooms
        }

        // Check zone restriction if MOB_STAY_ZONE
        // Legacy: mobact.c:189-192
        if (mob.Definition.ParsedFlags.HasFlag(MobFlags.StayZone))
        {
            // Only wander if target room is in same zone
            if (currentRoom.ZoneId != null && targetRoom.ZoneId != null && 
                currentRoom.ZoneId != targetRoom.ZoneId)
            {
                return; // Don't leave zone
            }
        }

        worldState.Population.Move(mob, targetRoomId);
        mob.LastDirection = roll;
        // TODO: Send act() message: mob leaves in direction
        // TODO: Send act() message to new room: mob arrives from opposite direction
    }

    private void ProcessSentinelReturnHome(MobInstance mob, int roomId, IWorldState worldState)
    {
        // Legacy: mobact.c:195-199
        if (mob.Hometown == null || mob.Hometown == roomId)
        {
            return; // Already home or no hometown set
        }

        if (mob.Fighting != null)
        {
            return; // Don't return home while fighting
        }

        // Use pathfinding to find way home
        // Legacy: perform_track(ch, ch->player.hometown, 100);
        var path = _pathfinding.FindPath(
            worldState,
            startRoomId: roomId,
            targetRoomId: mob.Hometown.Value,
            maxDistance: 100,
            respectNoMob: true,
            stayInZone: false);

        if (path != null)
        {
            mob.TrackingPath = path;
        }
    }

    /// <returns>Whether it attacked someone</returns>
    private async Task<bool> ProcessAggressiveAsync(
        MobInstance mob,
        int roomId,
        ShowMessages show)
    {
        // Legacy: mobact.c:218-242
        foreach (var player in _visible.InRoom(mob, roomId).Players.ToList())
        {
            // Skip if player has NOHASSLE flag
            // TODO: Check PRF_FLAGGED(tmp_ch, PRF_NOHASSLE)
            
            // Check wimpy flag - don't attack awake targets if wimpy
            if (mob.Definition.ParsedFlags.HasFlag(MobFlags.Wimpy) && player.Position >= Position.Sleeping)
            {
                continue;
            }

            // Check alignment-specific aggro
            bool shouldAttack = false;

            if (mob.Definition.ParsedFlags.HasFlag(MobFlags.AggressiveEvil))
            {
                // Attack evil players (alignment <= -350)
                shouldAttack = player.Alignment <= -350;
            }
            else if (mob.Definition.ParsedFlags.HasFlag(MobFlags.AggressiveGood))
            {
                // Attack good players (alignment >= 350)
                shouldAttack = player.Alignment >= 350;
            }
            else if (mob.Definition.ParsedFlags.HasFlag(MobFlags.AggressiveNeutral))
            {
                // Attack neutral players (alignment -349 to +349)
                shouldAttack = player.Alignment > -350 && player.Alignment < 350;
            }
            else
            {
                // No alignment restriction - attack anyone
                shouldAttack = true;
            }

            if (shouldAttack)
            {
                // Found a target, stop searching
                return await _attackStarter.StartAsync(mob, player, attack => _triggerOrBlow.Take(attack), show);
            }
        }

        return false;
    }

    private async Task ProcessMemoryAsync(
        MobInstance mob,
        int roomId,
        IWorldState worldState,
        ShowMessages show)
    {
        // Legacy: mobact.c:244-270
        
        // Find remembered players. One the mob can't see is neither attacked nor tracked, and still remembered
        PlayerState? victim = null;

        foreach (var player in _visible.InGame(mob).Players)
        {
            // Check if this player is in mob's memory
            if (!mob.Memory.Contains(player.Id))
            {
                continue;
            }

            victim = player;

            // If victim is in same room, attack or follow
            if (victim.RoomId == roomId)
            {
                // Attack the remembered enemy. Nobody else is looked at after it: it may have taken them out of the game
                if (await _attackStarter.StartAsync(
                        mob, victim, attack => AfterRecognizing(attack, _triggerOrBlow.Take(attack)), show))
                {
                    return;
                }

                // Refused, e.g. in a lawful room (legacy mobact.c:256): just follow instead of attacking
                // TODO: Call do_follow(ch, GET_NAME(vict), 0, 0)
            }
        }

        // If victim not in same room, track them
        if (victim != null && victim.RoomId != roomId)
        {
            // Only track if not sentinel and mob is healthy enough
            if (!mob.Definition.ParsedFlags.HasFlag(MobFlags.Sentinel) &&
                mob.HitPoints + mob.Level > mob.MaxHitPoints)
            {
                // TODO: Implement annoy_hunted_victim() - random taunts
                
                // Use pathfinding to hunt down the victim
                // Legacy: perform_track(ch, IN_ROOM(vict), GET_LEVEL(ch))
                var maxDistance = Math.Max((int)mob.Level, 10); // Use mob level as max distance, minimum 10
                
                var path = _pathfinding.FindPath(
                    worldState,
                    startRoomId: roomId,
                    targetRoomId: victim.RoomId,
                    maxDistance: maxDistance,
                    respectNoMob: true,
                    stayInZone: false);

                if (path != null)
                {
                    mob.TrackingPath = path;
                }
            }
        }
    }
}

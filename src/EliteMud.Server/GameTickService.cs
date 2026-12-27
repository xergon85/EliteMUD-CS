using EliteMud.Application.Ai;
using EliteMud.Application.Characters;
using EliteMud.Application.Combat;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Session;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Data;
using EliteMud.Data.Repositories;
using EliteMud.Game;
using EliteMud.Server.Adapters.Commands.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace EliteMud.Server;

/// <summary>
/// Background service that handles periodic game ticks.
/// Runs combat every 2 seconds (PULSE_VIOLENCE).
/// Runs regeneration every 75 seconds (MUD hour).
/// Runs auto-save every 5 minutes.
/// </summary>
internal sealed class GameTickService
{
    private readonly ICharacterOutput _output;
    private readonly ActMessenger _act;
    private readonly IServiceProvider _serviceProvider;
    private readonly IWorldState _worldState;
    private readonly CombatRound _combatRound;
    private readonly CombatDamage _damage;
    private readonly EffectiveStats _stats;
    private readonly SkillMessageSender _messageSender;
    private readonly CharacterSaveQueue _saveQueue;
    private readonly MobAiService _mobAiService;
    private readonly Departures _departures;
    private readonly IdleCharacters _idle;
    private readonly ILogger<GameTickService> _log;
    
    private readonly TimeSpan _combatInterval = TimeSpan.FromSeconds(2); // PULSE_VIOLENCE
    private readonly TimeSpan _gainInterval = TimeSpan.FromSeconds(6); // PULSE_GAIN - increment gain_count based on position (legacy: 6 seconds)
    private readonly TimeSpan _regenInterval = TimeSpan.FromSeconds(75); // SECS_PER_MUD_HOUR - apply regeneration (legacy: 75 seconds)
    private readonly TimeSpan _autoSaveInterval = TimeSpan.FromMinutes(5); // Auto-save every 5 minutes
    
    private int _tickCount;
    private DateTime _lastGain = DateTime.UtcNow;
    private DateTime _lastRegen = DateTime.UtcNow;
    private DateTime _lastAutoSave = DateTime.UtcNow;
    private readonly GameStateGate _gate;

    public GameTickService(
        ICharacterOutput output,
        ActMessenger act,
        IServiceProvider serviceProvider,
        IWorldState worldState,
        CombatRound combatRound,
        CombatDamage damage,
        EffectiveStats stats,
        SkillMessageSender messageSender,
        CharacterSaveQueue saveQueue,
        MobAiService mobAiService,
        Departures departures,
        IdleCharacters idle,
        GameStateGate gate,
        ILogger<GameTickService> log)
    {
        _departures = departures;
        _idle = idle;
        _gate = gate;
        _log = log;
        _output = output;
        _act = act;
        _serviceProvider = serviceProvider;
        _worldState = worldState;
        _combatRound = combatRound;
        _damage = damage;
        _stats = stats;
        _messageSender = messageSender;
        _saveQueue = saveQueue;
        _mobAiService = mobAiService;
    }

    public async Task RunAsync(CancellationToken stoppingToken)
    {
        _log.LogInformation(
            "[GameTick] Service started. Combat: {Combat}s, Gain: {Gain}s, Regen: {Regen}s, Auto-save: {AutoSave}min",
            _combatInterval.TotalSeconds, _gainInterval.TotalSeconds, _regenInterval.TotalSeconds,
            _autoSaveInterval.TotalMinutes);
        
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(_combatInterval, stoppingToken);

            // One tick pass at a time with commands, joins and saves (#61)
            using var gate = await _gate.EnterAsync(stoppingToken);
            try
            {
                _tickCount++;
                
                // Combat runs every tick (2 seconds)
                await ProcessCombatRoundAsync(stoppingToken);
                
                // Mob AI runs every tick (same as combat)
                await ProcessMobAiAsync(stoppingToken);
                
                // Gain count increment runs every 2 seconds (same as combat for simplicity)
                if (DateTime.UtcNow - _lastGain >= _gainInterval)
                {
                    ProcessGainIncrement();
                    _lastGain = DateTime.UtcNow;
                }
                
                // Those who left and aren't saved yet are tried again, once per tick
                ProcessLeaving();

                // Affects, regeneration and the idle count run every game hour (75 seconds)
                if (DateTime.UtcNow - _lastRegen >= _regenInterval)
                {
                    ProcessAffects();
                    ProcessRegeneration();
                    ProcessPortalTimeouts();
                    ProcessIdle();
                    _lastRegen = DateTime.UtcNow;
                }

                // Characters that asked for a save (e.g. after a level-up) are saved right away
                ProcessRequestedSaves(stoppingToken);

                // Auto-save runs every 5 minutes
                if (DateTime.UtcNow - _lastAutoSave >= _autoSaveInterval)
                {
                    await ProcessAutoSaveAsync(stoppingToken);
                    _lastAutoSave = DateTime.UtcNow;
                }
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "[GameTick] Error during tick");
            }
        }
    }

    internal Task ProcessCombatRoundAsync(CancellationToken cancellationToken) =>
        _combatRound.RunAsync(Showing(cancellationToken));

    private ShowMessages Showing(CancellationToken cancellationToken) =>
        (messages, actor) => _messageSender.SendAsync(messages, actor, cancellationToken);

    /// <summary>
    /// Increment gain_count for all players based on their position.
    /// This accumulator is used in regeneration formulas.
    /// Legacy: check_gain() in comm.c runs every PULSE_GAIN
    /// </summary>
    private void ProcessGainIncrement()
    {
        foreach (var player in _worldState.Population.Players.ToList())
        {
            try
            {
                RegenerationService.IncrementGainCount(player);
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "[Gain] Error incrementing gain for player {Player}", player.Name);
            }
        }
    }

    /// <summary>
    /// One game hour of every character's affects, players and mobs alike, wherever they are. What wore off is told to
    /// the character only, as an act message (legacy act TO_CHAR), so a choice in it is made as it is told, and it
    /// reaches nobody for a mob. Legacy: affect_update(), spell_parser.c:43
    /// </summary>
    internal void ProcessAffects()
    {
        foreach (var character in _worldState.Population.Players.Concat<ICombatant>(_worldState.Population.Mobs).ToList())
        {
            try
            {
                // One message per affect, however many bonuses it has (bless)
                foreach (var affect in character.TickAffects())
                {
                    // The affect's own line if it has one, $N the one it was on; its name is text, never part of the line
                    _act.ToChar(character, affect.WearOffMessage ?? "The $t spell wears off.", character,
                        textArg: affect.Name.ToLowerInvariant());
                }
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "[Affects] Error ticking the affects of {Character}", character.Name);
            }
        }
    }

    /// <summary>
    /// One game hour of every player's body: the dying bleed, and everyone else recovers, never both in the same hour.
    /// Legacy: point_update(), limits.c:592-610
    /// </summary>
    internal void ProcessRegeneration()
    {
        var players = _worldState.Population.Players.ToList();
        
        if (players.Count == 0)
        {
            return; // No players online, skip
        }

        int playersRegenerated = 0;
        
        foreach (var player in players)
        {
            try
            {
                if (Dying.Is(player))
                {
                    Bleed(player);
                    continue;
                }

                // Apply regeneration
                var effectiveMaxHP = _stats.Read<MaxHit>(player).Value;
                var effectiveMaxMana = _stats.Read<MaxMana>(player).Value;
                var effectiveMaxMove = _stats.Read<MaxMovement>(player).Value;
                var regenerated = RegenerationService.RegeneratePlayer(player, effectiveMaxHP, effectiveMaxMana, effectiveMaxMove);

                if (regenerated.Any)
                {
                    playersRegenerated++;
                }

                if (regenerated.RegainedConsciousness)
                {
                    foreach (var message in RegainConsciousness.Messages(player))
                    {
                        _act.Send(player, message);
                    }
                }
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "[Regen] Error regenerating player {Player}", player.Name);
            }
        }
        
        if (playersRegenerated > 0)
        {
            _log.LogDebug(
                "[Regen] Tick #{Tick}: {Regenerated}/{Players} players regenerated",
                _tickCount, playersRegenerated, players.Count);
        }
    }

    /// <summary>A dying player loses hit points instead of recovering, and may die of it.</summary>
    private void Bleed(PlayerState player)
    {
        var room = player.RoomId; // a death takes them out of it
        var outcome = _damage.HurtSelf(player, player.Position == Position.MortallyWounded ? 2 : 1);
        foreach (var message in Dying.HourMessages(outcome.VictimDied).Concat(outcome.Messages))
        {
            _act.Send(player, message, room);
        }
    }

    /// <summary>
    /// Close activated portals whose open time has run out.
    /// Legacy: portal timeout code in point_update(), limits.c:631
    /// </summary>
    private void ProcessPortalTimeouts()
    {
        var closedPortals = _worldState.TickPortals();
        if (closedPortals.Count == 0)
        {
            return;
        }

        foreach (var (roomId, portal) in closedPortals)
        {
            var message = $"The {portal.Definition.ShortDescription} closes mysteriously.";
            foreach (var player in _worldState.Population.PlayersIn(roomId))
            {
                _output.SendLine(player, message);
            }
        }
    }

    /// <summary>One game hour of everyone's idle count (<see cref="IdleCharacters"/>). Under the gate.</summary>
    internal void ProcessIdle() => _idle.PassHour();

    /// <summary>Saves those again who left the game while saving failed. Under the gate.</summary>
    internal void ProcessLeaving() => _departures.TryAgain();

    /// <summary>
    /// Queues a save of everyone in the world who asked for one, whether or not they have a connection. One who has left
    /// and is still online is saved by <see cref="Departures"/>, and nobody can change them since. Under the gate.
    /// </summary>
    internal void ProcessRequestedSaves(CancellationToken cancellationToken)
    {
        foreach (var player in _worldState.Population.Players.Where(player => player.SaveRequested).ToList())
        {
            player.SaveRequested = false;
            var saved = _saveQueue.QueueSaveAndWaitAsync(player, cancellationToken);

            // Don't block the tick on the database (the save worker needs the gate this tick holds)
            _ = RetryIfFailedAsync(saved, player, _gate, _log);
        }
    }

    /// <summary>
    /// If a requested save fails, ask again so a later tick retries. The flag is part of the player, so it is set
    /// under the game state gate like any other change (#61).
    /// </summary>
    internal static async Task RetryIfFailedAsync(Task<bool> saved, PlayerState player, GameStateGate gate, ILogger log)
    {
        bool succeeded;
        try
        {
            succeeded = await saved;
        }
        catch (Exception ex)
        {
            log.LogError(ex, "[Save] Requested save of {Player} threw", player.Name);
            succeeded = false;
        }

        if (succeeded)
        {
            return;
        }

        log.LogWarning("[Save] Requested save of {Player} failed; retrying next tick", player.Name);
        using (await gate.EnterAsync(CancellationToken.None))
        {
            player.SaveRequested = true;
        }
    }

    /// <summary>Queues a save of everyone in the world, as <see cref="ProcessRequestedSaves"/> does. Under the gate.</summary>
    internal async Task ProcessAutoSaveAsync(CancellationToken cancellationToken)
    {
        var players = _worldState.Population.Players.ToList();

        if (players.Count == 0)
        {
            return; // No players to save
        }

        _log.LogDebug("[AutoSave] Queueing {Count} player(s) for save...", players.Count);
        
        // Queue all saves (fire-and-forget)
        // The save queue handles deduplication automatically
        foreach (var player in players)
        {
            await _saveQueue.QueueSaveAsync(player, cancellationToken);
        }
        
        _log.LogDebug("[AutoSave] All saves queued");
    }

    /// <summary>
    /// Process mob AI for all mobs in the world.
    /// Legacy: mobile_activity() in mobact.c:347-386
    /// </summary>
    internal async Task ProcessMobAiAsync(CancellationToken cancellationToken)
    {
        var show = Showing(cancellationToken);

        // Process each room's mobs
        foreach (var room in _worldState.World.Rooms.Values)
        {
            var mobs = _worldState.Population.MobsIn(room.Id);
            
            // ToList to avoid modification during iteration (mobs may move to different rooms)
            foreach (var mob in mobs.ToList())
            {
                try
                {
                    await _mobAiService.ProcessMobTickAsync(mob, room.Id, _worldState, show);
                }
                catch (Exception ex)
                {
                    _log.LogError(ex, "[MobAI] Error processing mob {MobId} in room {RoomId}", mob.InstanceId, room.Id);
                }
            }
        }
    }
}

using System.Threading.Channels;
using EliteMud.Application.Session;
using EliteMud.Data;
using EliteMud.Game;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace EliteMud.Server;

/// <summary>
/// Background service that processes character save requests in a queue.
/// Ensures all saves use the same DbContext scope, preventing concurrency conflicts.
/// </summary>
internal sealed class CharacterSaveQueue : IDisposable
{
    private readonly Channel<SaveRequest> _channel;
    private readonly IServiceProvider _serviceProvider;
    private readonly Task _processingTask;
    private readonly CancellationTokenSource _cts;
    private readonly GameStateGate _gate;
    private readonly ILogger<CharacterSaveQueue> _log;

    /// <summary>
    /// The number last given out. Requests and snapshots share one count, so their numbers tell which came first; the
    /// computer's clock can't, since it can be set back.
    /// </summary>
    private long _lastNumber;

    public CharacterSaveQueue(IServiceProvider serviceProvider, GameStateGate gate, ILogger<CharacterSaveQueue> log)
    {
        _log = log;
        _gate = gate;
        _serviceProvider = serviceProvider;
        _channel = Channel.CreateUnbounded<SaveRequest>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });
        _cts = new CancellationTokenSource();
        _processingTask = Task.Run(() => ProcessSavesAsync(_cts.Token));
    }

    private long NextNumber() => Interlocked.Increment(ref _lastNumber);

    /// <summary>
    /// Queue a save of the player, under their own <see cref="PlayerState.Id"/>. Returns immediately without blocking.
    /// </summary>
    public async ValueTask QueueSaveAsync(PlayerState playerState, CancellationToken cancellationToken = default)
    {
        var request = new SaveRequest(playerState, NextNumber());
        await _channel.Writer.WriteAsync(request, cancellationToken);
    }

    /// <summary>
    /// Queue a save of the player, under their own <see cref="PlayerState.Id"/>, and wait for it to complete: false if it
    /// failed, also because the queue stopped first. Never wait for it while holding the <see cref="GameStateGate"/>,
    /// which the save needs.
    /// </summary>
    public async Task<bool> QueueSaveAndWaitAsync(PlayerState playerState, CancellationToken cancellationToken = default)
    {
        // Whoever waits goes on by themselves, not on the queue's worker
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var request = new SaveRequest(playerState, NextNumber(), tcs);
        await _channel.Writer.WriteAsync(request, cancellationToken);
        return await tcs.Task;
    }

    private async Task ProcessSavesAsync(CancellationToken cancellationToken)
    {
        // The number of the last snapshot of each character that was stored (deduplication)
        var lastStored = new Dictionary<int, long>();

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var request = await _channel.Reader.ReadAsync(cancellationToken);

                // Deduplicate: a save reads the live PlayerState, so a snapshot taken after this request was made
                // already stored everything the request wanted. Anything older could miss changes, so save again.
                if (lastStored.TryGetValue(request.CharacterId, out var stored) && stored > request.Number)
                {
                    _log.LogDebug(
                        "[SaveQueue] Skipping save for character {CharacterId}: a later save already covered it",
                        request.CharacterId);
                    request.Complete(true);
                    continue;
                }

                try
                {
                    // Process the save in a new scope
                    using var scope = _serviceProvider.CreateScope();
                    var repository = scope.ServiceProvider.GetRequiredService<ICharacterRepository>();

                    var character = await repository.GetByIdAsync(request.CharacterId, cancellationToken);
                    if (character != null)
                    {
                        // Read the live player under the gate (#61), so the game isn't changing it mid-copy;
                        // the database work stays outside
                        long snapshot;
                        using (await _gate.EnterAsync(cancellationToken))
                        {
                            // Numbered before the copy: a request made during it counts as later, and is saved again
                            snapshot = NextNumber();
                            CharacterMapper.UpdateCharacterFromPlayerState(character, request.PlayerState);
                        }

                        await repository.UpdateAsync(character, cancellationToken);
                        
                        lastStored[request.CharacterId] = snapshot;
                        request.Complete(true);
                    }
                    else
                    {
                        _log.LogWarning("[SaveQueue] Character {CharacterId} not found in database", request.CharacterId);
                        request.Complete(false);
                    }
                }
                catch (Exception ex)
                {
                    _log.LogError(ex, "[SaveQueue] Saving character {CharacterId} failed", request.CharacterId);
                    request.Complete(false);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ChannelClosedException)
            {
                // Dispose() completed the channel: shut down without faulting the processing task
                break;
            }
        }

        // Nobody may wait forever for a save that won't come: a leaving character stays online until theirs is done
        while (_channel.Reader.TryRead(out var unsaved))
        {
            unsaved.Complete(false);
        }
    }

    public void Dispose()
    {
        _channel.Writer.Complete();
        _cts.Cancel();
        _processingTask.Wait(TimeSpan.FromSeconds(5));
        _cts.Dispose();
    }

    private record SaveRequest(
        PlayerState PlayerState,
        long Number,
        TaskCompletionSource<bool>? CompletionSource = null)
    {
        public int CharacterId => PlayerState.Id;

        public void Complete(bool success)
        {
            CompletionSource?.TrySetResult(success);
        }
    }
}

using System.Collections.Concurrent;

namespace EliteMud.Server;

/// <summary>
/// One lock per character id, for deciding whether a character is in the game and acting on it: entering, from that
/// check through loading to being in the world, and deleting. Unlike <see cref="GameStateGate"/> it may be held during
/// database work. Always take it before the gate, never while holding the gate. Not re-entrant.
/// </summary>
internal sealed class CharacterLocks
{
    // Kept for as long as the server runs: one small object for each character someone entered with or deleted
    private readonly ConcurrentDictionary<int, CharacterLock> _locks = new();

    /// <summary>Wait for the character's lock; dispose the result to let the next one in.</summary>
    public async Task<Releaser> EnterAsync(int characterId, CancellationToken cancellationToken)
    {
        var characterLock = _locks.GetOrAdd(characterId, _ => new CharacterLock());

        // Whoever finds it free doesn't wait, and isn't counted
        if (!characterLock.Semaphore.Wait(0, cancellationToken))
        {
            Interlocked.Increment(ref characterLock.Waiting);
            try
            {
                await characterLock.Semaphore.WaitAsync(cancellationToken);
            }
            finally
            {
                Interlocked.Decrement(ref characterLock.Waiting);
            }
        }

        return new Releaser(characterLock.Semaphore);
    }

    /// <summary>How many are waiting for the character's lock while someone else has it (tests).</summary>
    internal int Waiting(int characterId) =>
        _locks.TryGetValue(characterId, out var characterLock) ? Volatile.Read(ref characterLock.Waiting) : 0;

    private sealed class CharacterLock
    {
        public readonly SemaphoreSlim Semaphore = new(1, 1);
        public int Waiting;
    }

    public readonly struct Releaser : IDisposable
    {
        private readonly SemaphoreSlim _semaphore;

        internal Releaser(SemaphoreSlim semaphore) => _semaphore = semaphore;

        public void Dispose() => _semaphore.Release();
    }
}

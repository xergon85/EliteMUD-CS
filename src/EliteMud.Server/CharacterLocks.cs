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
    private readonly ConcurrentDictionary<int, SemaphoreSlim> _locks = new();

    /// <summary>Wait for the character's lock; dispose the result to let the next one in.</summary>
    public async Task<Releaser> EnterAsync(int characterId, CancellationToken cancellationToken)
    {
        var semaphore = _locks.GetOrAdd(characterId, _ => new SemaphoreSlim(1, 1));
        await semaphore.WaitAsync(cancellationToken);
        return new Releaser(semaphore);
    }

    public readonly struct Releaser : IDisposable
    {
        private readonly SemaphoreSlim _semaphore;

        internal Releaser(SemaphoreSlim semaphore) => _semaphore = semaphore;

        public void Dispose() => _semaphore.Release();
    }
}

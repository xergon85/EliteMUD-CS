using EliteMud.Application.Session.Authentication;
using EliteMud.Data;

namespace EliteMud.Server;

/// <summary>
/// Deletes a character who isn't in the game. The character's lock keeps them from entering meanwhile, as
/// <see cref="TelnetServer"/> takes it to enter; the database work is outside the gate.
/// </summary>
internal sealed class CharacterDeletion(
    ICharacterRepository characters,
    ConnectionRegistry connections,
    CharacterLocks locks,
    GameStateGate gate) : ICharacterDeletion
{
    public async Task<bool> TryDeleteAsync(int characterId, CancellationToken cancellationToken = default)
    {
        using var entering = await locks.EnterAsync(characterId, cancellationToken);
        using (await gate.EnterAsync(cancellationToken))
        {
            if (connections.FindOnline(characterId) is not null)
            {
                return false;
            }
        }

        await characters.DeleteAsync(characterId, cancellationToken);
        return true;
    }
}

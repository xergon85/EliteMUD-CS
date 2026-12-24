namespace EliteMud.Application.Session.Authentication;

/// <summary>Deletes a character from the menu. The server implements it: it knows who is in the game.</summary>
public interface ICharacterDeletion
{
    /// <summary>
    /// Deletes the character, unless they are in the game: then nothing changes and it returns false. They can't enter
    /// the game between the check and the deletion.
    /// </summary>
    Task<bool> TryDeleteAsync(int characterId, CancellationToken cancellationToken = default);
}

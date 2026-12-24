using Microsoft.EntityFrameworkCore;
using EliteMud.Data.Entities;

namespace EliteMud.Data.Repositories;

public class CharacterRepository : ICharacterRepository
{
    private readonly EliteMudDbContext _context;
    private readonly TimeProvider _clock;

    /// <param name="clock">Tells when a character is deleted and how long its name is held; the system's by default</param>
    public CharacterRepository(EliteMudDbContext context, TimeProvider? clock = null)
    {
        _context = context;
        _clock = clock ?? TimeProvider.System;
    }

    private DateTime UtcNow => _clock.GetUtcNow().UtcDateTime;

    public async Task<Character?> GetByIdAsync(int characterId, CancellationToken cancellationToken = default)
    {
        return await _context.Characters
            .Include(c => c.Equipment)
            .FirstOrDefaultAsync(c => c.CharacterId == characterId && c.DeletedAt == null, cancellationToken);
    }

    public async Task<Character?> GetByNameAsync(string name, CancellationToken cancellationToken = default)
    {
        return await _context.Characters
            .Include(c => c.Equipment)
            .FirstOrDefaultAsync(c => c.Name == name && c.DeletedAt == null, cancellationToken);
    }

    public async Task<IReadOnlyList<Character>> GetByAccountIdAsync(int accountId, CancellationToken cancellationToken = default)
    {
        // Not tracked: the connection's context would otherwise give the character as listed here when it is played,
        // not as another connection has saved it since
        return await _context.Characters
            .AsNoTracking()
            .Where(c => c.AccountId == accountId && c.DeletedAt == null)
            .OrderByDescending(c => c.LastPlayed)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> IsNameFreeAsync(string name, int accountId, CancellationToken cancellationToken = default)
    {
        return !await _context.Characters
            .AnyAsync(CharacterNameRule.KeepsNameFrom(accountId, name, UtcNow), cancellationToken);
    }

    public async Task<CharacterCreation> CreateAsync(Character character, CancellationToken cancellationToken = default)
    {
        // SQLite lets one write transaction begin at a time (BEGIN IMMEDIATE), so nobody can take the name, or take
        // and delete it, between the check and the save
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        if (!await IsNameFreeAsync(character.Name, character.AccountId, cancellationToken))
        {
            return new CharacterCreation.NameTaken();
        }

        character.CreatedAt = UtcNow;
        character.DeletedAt = null;

        try
        {
            _context.Characters.Add(character);
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        finally
        {
            // A failed save must not be tried again by the connection's next one
            _context.ChangeTracker.Clear();
        }

        return new CharacterCreation.Created(character);
    }

    public async Task UpdateAsync(Character character, CancellationToken cancellationToken = default)
    {
        character.LastPlayed = DateTime.UtcNow;
        
        try
        {
            _context.Characters.Update(character);
            // Only DeleteAsync decides this: a save that read the character before it was deleted must not revive it
            _context.Entry(character).Property(c => c.DeletedAt).IsModified = false;
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Character was modified or deleted by another process
            // Detach the stale entity and re-fetch
            var entry = _context.Entry(character);
            entry.State = EntityState.Detached;
            
            // Re-fetch the latest version
            var freshCharacter = await _context.Characters
                .Include(c => c.Equipment)
                .FirstOrDefaultAsync(c => c.CharacterId == character.CharacterId, cancellationToken);
                
            if (freshCharacter == null)
            {
                // Character was deleted - nothing to update
                return;
            }
            
            // Apply our changes to the fresh entity
            var deletedAt = freshCharacter.DeletedAt;
            _context.Entry(freshCharacter).CurrentValues.SetValues(character);
            freshCharacter.DeletedAt = deletedAt;

            // Clear and rebuild equipment navigation property
            freshCharacter.Equipment.Clear();
            foreach (var item in character.Equipment)
            {
                freshCharacter.Equipment.Add(item);
            }
            
            try
            {
                await _context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                // If it fails again, just give up to avoid infinite loops
                // The next auto-save will catch it
            }
        }
    }

    public async Task DeleteAsync(int characterId, CancellationToken cancellationToken = default)
    {
        // Soft delete. One already deleted keeps its time, so its name isn't held any longer
        var now = UtcNow;
        await _context.Characters
            .Where(c => c.CharacterId == characterId && c.DeletedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.DeletedAt, now), cancellationToken);
    }

    public async Task<int> GetCharacterCountByAccountIdAsync(int accountId, CancellationToken cancellationToken = default)
    {
        return await _context.Characters
            .CountAsync(c => c.AccountId == accountId && c.DeletedAt == null, cancellationToken);
    }
}

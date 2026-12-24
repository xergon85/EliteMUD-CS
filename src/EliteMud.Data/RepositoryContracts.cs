using System.Data.Common;
using EliteMud.Game;
using EliteMud.Data.Entities;

namespace EliteMud.Data;

public interface ISqliteConnectionFactory
{
    ValueTask<DbConnection> OpenConnectionAsync(CancellationToken cancellationToken);
}

public interface IWorldRepository
{
    ValueTask<WorldDefinition?> LoadWorldAsync(CancellationToken cancellationToken);
    ValueTask SaveWorldAsync(WorldDefinition world, CancellationToken cancellationToken);
}

public interface IScriptRepository
{
    ValueTask<IReadOnlyList<ScriptDefinition>> LoadScriptsAsync(CancellationToken cancellationToken);
    ValueTask SaveScriptAsync(ScriptDefinition script, CancellationToken cancellationToken);
}

public interface IAccountRepository
{
    Task<Account?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default);
    Task<Account?> GetByIdAsync(int accountId, CancellationToken cancellationToken = default);

    /// <summary>Stores the account, unless its name was taken in the meantime; then nothing is stored.</summary>
    Task<AccountCreation> CreateAsync(Account account, CancellationToken cancellationToken = default);
    Task UpdateLastLoginAsync(int accountId, CancellationToken cancellationToken = default);
}

/// <summary>What came of creating an account.</summary>
public abstract record AccountCreation
{
    private AccountCreation()
    {
    }

    public sealed record Created(Account Account) : AccountCreation;

    public sealed record NameTaken : AccountCreation;
}

public interface ICharacterRepository
{
    Task<Character?> GetByIdAsync(int characterId, CancellationToken cancellationToken = default);
    Task<Character?> GetByNameAsync(string name, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Character>> GetByAccountIdAsync(int accountId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether the account could create a character with that name now, by <see cref="CharacterNameRule"/>. The name
    /// can be taken before it does, so <see cref="CreateAsync"/> asks again.
    /// </summary>
    Task<bool> IsNameFreeAsync(string name, int accountId, CancellationToken cancellationToken = default);

    /// <summary>Stores the character, unless <see cref="CharacterNameRule"/> refuses its name; then nothing is stored.</summary>
    Task<CharacterCreation> CreateAsync(Character character, CancellationToken cancellationToken = default);
    Task UpdateAsync(Character character, CancellationToken cancellationToken = default);

    /// <summary>Marks the character as deleted now; it stays stored.</summary>
    Task DeleteAsync(int characterId, CancellationToken cancellationToken = default);
    Task<int> GetCharacterCountByAccountIdAsync(int accountId, CancellationToken cancellationToken = default);
}

/// <summary>What came of creating a character.</summary>
public abstract record CharacterCreation
{
    private CharacterCreation()
    {
    }

    public sealed record Created(Character Character) : CharacterCreation;

    public sealed record NameTaken : CharacterCreation;
}

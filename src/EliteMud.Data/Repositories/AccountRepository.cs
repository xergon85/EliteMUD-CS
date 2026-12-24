using Microsoft.EntityFrameworkCore;
using EliteMud.Data.Entities;

namespace EliteMud.Data.Repositories;

public class AccountRepository : IAccountRepository
{
    private readonly EliteMudDbContext _context;

    public AccountRepository(EliteMudDbContext context)
    {
        _context = context;
    }

    // Reads don't track: a connection's context lives as long as the connection, and a tracked character would hide
    // what other connections have saved since
    public async Task<Account?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default)
    {
        return await _context.Accounts
            .AsNoTracking()
            .Include(a => a.Characters.Where(c => c.DeletedAt == null))
            .FirstOrDefaultAsync(a => a.Username == username, cancellationToken);
    }

    public async Task<Account?> GetByIdAsync(int accountId, CancellationToken cancellationToken = default)
    {
        return await _context.Accounts
            .AsNoTracking()
            .Include(a => a.Characters.Where(c => c.DeletedAt == null))
            .FirstOrDefaultAsync(a => a.AccountId == accountId, cancellationToken);
    }

    public async Task<AccountCreation> CreateAsync(Account account, CancellationToken cancellationToken = default)
    {
        // SQLite lets one write transaction begin at a time (BEGIN IMMEDIATE), so nobody can take the name between
        // the check and the save
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        if (await _context.Accounts.AnyAsync(a => a.Username == account.Username, cancellationToken))
        {
            return new AccountCreation.NameTaken();
        }

        account.CreatedAt = DateTime.UtcNow;
        account.IsActive = true;

        try
        {
            _context.Accounts.Add(account);
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        finally
        {
            // A failed save must not be tried again by the connection's next one
            _context.ChangeTracker.Clear();
        }

        return new AccountCreation.Created(account);
    }

    public async Task UpdateLastLoginAsync(int accountId, CancellationToken cancellationToken = default)
    {
        var account = await _context.Accounts.FindAsync([accountId], cancellationToken);
        if (account != null)
        {
            account.LastLogin = DateTime.UtcNow;
            await _context.SaveChangesAsync(cancellationToken);
        }
    }
}

using FocusLab.Application.Abstractions;
using FocusLab.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace FocusLab.Infrastructure.Persistence;

public class AccountRepository : IAccountRepository
{
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly ILogger<AccountRepository> _logger;

    public AccountRepository(IDbContextFactory<AppDbContext> factory, ILogger<AccountRepository>? logger = null)
    {
        _factory = factory;
        _logger = logger ?? NullLogger<AccountRepository>.Instance;
    }

    public async Task<Account?> GetLocalAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == Account.LocalAccountId, ct);
    }

    public async Task<Account?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct);
    }

    public async Task<Account?> GetByEmailAsync(string email, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Email == email, ct);
    }

    public async Task UpdateAsync(Account account, CancellationToken ct = default)
    {
        try
        {
            await using var db = await _factory.CreateDbContextAsync(ct);
            db.Accounts.Update(account);
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            // Наприклад, порушення унікального індексу пошти. Значення полів не логуємо.
            _logger.LogError(ex, "Не вдалося оновити акаунт {AccountId}", account.Id);
            throw;
        }
    }
}

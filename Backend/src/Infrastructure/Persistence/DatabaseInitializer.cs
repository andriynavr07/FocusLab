using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace FocusLab.Infrastructure.Persistence;

public static class DatabaseInitializer
{
    /// <summary>
    /// Створює БД і застосовує міграції. Викликається ДО показу головного вікна.
    /// </summary>
    public static async Task InitializeAsync(
        IDbContextFactory<AppDbContext> factory,
        CancellationToken ct = default,
        ILogger? logger = null)
    {
        logger ??= NullLogger.Instance;
        await using var db = await factory.CreateDbContextAsync(ct);

        var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
        if (pending.Count == 0)
        {
            logger.LogInformation("База даних актуальна, міграцій для застосування немає");
        }
        else
        {
            logger.LogInformation("Застосовуємо міграції ({Count}): {Migrations}",
                pending.Count, string.Join(", ", pending));
        }

        try
        {
            await db.Database.MigrateAsync(ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Не вдалося застосувати міграції бази даних");
            throw;
        }

        if (pending.Count > 0)
            logger.LogInformation("Міграції застосовано: {Count}", pending.Count);

        // WAL краще працює з частими короткими записами; налаштування зберігається у файлі БД.
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", ct);
    }
}

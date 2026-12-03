using FluentAssertions;
using FocusLab.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FocusLab.Infrastructure.Tests;

public class DatabaseInitializerTests
{
    [Fact]
    public async Task InitializeAsync_EmptyDb_NoPendingMigrations()
    {
        using var database = new TestDatabase();

        await DatabaseInitializer.InitializeAsync(database.Factory);

        await using var db = database.CreateContext();
        (await db.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
        (await db.Database.GetAppliedMigrationsAsync()).Should().NotBeEmpty();
    }

    [Fact]
    public async Task InitializeAsync_LogsAppliedMigrations_ThenUpToDate()
    {
        using var database = new TestDatabase();
        var log = new ListLogger();

        await DatabaseInitializer.InitializeAsync(database.Factory, logger: log);
        log.Messages.Should().Contain(m => m.StartsWith("Застосовуємо міграції", StringComparison.Ordinal))
            .And.Contain(m => m.StartsWith("Міграції застосовано", StringComparison.Ordinal));

        log.Messages.Clear();
        await DatabaseInitializer.InitializeAsync(database.Factory, logger: log);
        log.Messages.Should().ContainSingle(m => m.Contains("міграцій для застосування немає", StringComparison.Ordinal));
    }

    private sealed class ListLogger : Microsoft.Extensions.Logging.ILogger
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId,
            TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Messages.Add(formatter(state, exception));
    }

    [Fact]
    public async Task InitializeAsync_CalledTwice_DoesNotFail()
    {
        using var database = new TestDatabase();
        await DatabaseInitializer.InitializeAsync(database.Factory);

        var second = () => DatabaseInitializer.InitializeAsync(database.Factory);

        await second.Should().NotThrowAsync();
    }

    [Fact]
    public async Task InitializeAsync_FileDb_SetsWalJournalMode()
    {
        var path = Path.Combine(Path.GetTempPath(), $"focuslab-tests-{Guid.NewGuid():N}.db");
        var connectionString = $"Data Source={path};Foreign Keys=True";
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connectionString).Options;

        try
        {
            await DatabaseInitializer.InitializeAsync(new TestDbContextFactory(options));

            await using var connection = new SqliteConnection(connectionString);
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA journal_mode;";
            var mode = (string?)await command.ExecuteScalarAsync();

            mode.Should().Be("wal");
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            foreach (var file in new[] { path, path + "-wal", path + "-shm" })
                if (File.Exists(file))
                    File.Delete(file);
        }
    }
}

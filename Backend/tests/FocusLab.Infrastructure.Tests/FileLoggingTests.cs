using FluentAssertions;
using FocusLab.Infrastructure.Logging;
using Microsoft.Extensions.Logging;
using Serilog.Extensions.Logging;

namespace FocusLab.Infrastructure.Tests;

public sealed class FileLoggingTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"focuslab-logs-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    private string[] LogFiles() => Directory.GetFiles(_dir, FileLogging.FilePrefix + "*.log");

    private static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private void Write(FileLoggingOptions options, Action<Microsoft.Extensions.Logging.ILogger> write)
    {
        // Dispose провайдера закриває Serilog-логер і дописує файл на диск.
        using (var serilog = FileLogging.CreateLogger(options))
        using (var provider = new SerilogLoggerProvider(serilog))
        {
            write(provider.CreateLogger("FocusLab.Tests.Source"));
        }
    }

    [Fact]
    public void CreatesDailyFile_WithUtcTimeLevelSourceAndMessage()
    {
        Write(new FileLoggingOptions(_dir), log => log.LogInformation("Задачу {TaskId} створено", 42));

        var files = LogFiles();
        files.Should().ContainSingle();
        Path.GetFileName(files[0]).Should().Be($"{FileLogging.FilePrefix}{DateTime.Now:yyyyMMdd}.log");

        var line = ReadShared(files[0]).Trim();
        line.Should().MatchRegex(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3}Z \[INF\] FocusLab\.Tests\.Source: Задачу 42 створено$");
    }

    [Fact]
    public void WritesException_OnNextLines()
    {
        Write(new FileLoggingOptions(_dir),
            log => log.LogError(new InvalidOperationException("boom"), "Помилка збереження"));

        var text = ReadShared(LogFiles().Single());
        text.Should().Contain("[ERR]").And.Contain("Помилка збереження")
            .And.Contain("System.InvalidOperationException: boom");
    }

    [Fact]
    public void BelowMinimumLevel_IsNotWritten()
    {
        Write(new FileLoggingOptions(_dir), log =>
        {
            log.LogDebug("debug-повідомлення");
            log.LogInformation("info-повідомлення");
        });

        var text = ReadShared(LogFiles().Single());
        text.Should().Contain("info-повідомлення").And.NotContain("debug-повідомлення");
    }

    [Fact]
    public void DebugLevel_WritesDebugMessages()
    {
        Write(new FileLoggingOptions(_dir) { MinimumLevel = LogLevel.Debug },
            log => log.LogDebug("debug-повідомлення"));

        ReadShared(LogFiles().Single()).Should().Contain("[DBG]");
    }

    [Fact]
    public void FrameworkInfoLogs_AreFiltered()
    {
        using (var serilog = FileLogging.CreateLogger(new FileLoggingOptions(_dir)))
        using (var provider = new SerilogLoggerProvider(serilog))
        {
            provider.CreateLogger("Microsoft.EntityFrameworkCore.Database.Command").LogInformation("SELECT 1");
            provider.CreateLogger("Microsoft.EntityFrameworkCore.Database.Command").LogWarning("slow query");
        }

        var text = ReadShared(LogFiles().Single());
        text.Should().NotContain("SELECT 1").And.Contain("slow query");
    }

    [Fact]
    public void RollsToNewFile_WhenSizeLimitReached()
    {
        var options = new FileLoggingOptions(_dir) { FileSizeLimitBytes = 1024, RetainedFileCount = 3 };

        Write(options, log =>
        {
            for (var i = 0; i < 100; i++)
                log.LogInformation("Рядок {Index} {Padding}", i, new string('x', 50));
        });

        var files = LogFiles();
        files.Length.Should().Be(3, "старіші файли понад RetainedFileCount видаляються");
        files.Should().Contain(f => Path.GetFileName(f).Contains('_'), "наступні файли дня мають суфікс _001, _002…");
    }

    [Fact]
    public void CreatesDirectory_IfMissing()
    {
        var nested = Path.Combine(_dir, "nested", "logs");

        Write(new FileLoggingOptions(nested), log => log.LogInformation("ok"));

        Directory.GetFiles(nested).Should().ContainSingle();
    }
}

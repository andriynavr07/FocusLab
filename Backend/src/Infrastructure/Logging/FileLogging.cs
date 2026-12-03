using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace FocusLab.Infrastructure.Logging;

/// <summary>Параметри файлового логу. Значення за замовчуванням — для робочого застосунку.</summary>
public sealed record FileLoggingOptions(string Directory)
{
    /// <summary>Мінімальний рівень для коду застосунку (у Debug-збірці App передає Debug).</summary>
    public LogLevel MinimumLevel { get; init; } = LogLevel.Information;

    /// <summary>Скільки файлів (днів) тримати; старіші видаляються автоматично.</summary>
    public int RetainedFileCount { get; init; } = 14;

    /// <summary>Ліміт одного файлу; при перевищенні починається новий (focuslab-20261203_001.log).</summary>
    public long FileSizeLimitBytes { get; init; } = 10 * 1024 * 1024;
}

/// <summary>Запис логів у файл: %AppData%\FocusLab\logs\focuslab-ГГГГММДД.log, новий файл щодня.</summary>
public static class FileLogging
{
    public const string FilePrefix = "focuslab-";

    /// <summary>Час у UTC, рівень, джерело (клас), повідомлення, виняток з нового рядка.</summary>
    public const string OutputTemplate =
        "{UtcTimestamp:yyyy-MM-dd HH:mm:ss.fff}Z [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}";

    /// <summary>Додає файловий логер до Microsoft.Extensions.Logging. Логер закривається разом з хостом.</summary>
    public static ILoggingBuilder AddFileLogging(this ILoggingBuilder builder, FileLoggingOptions options)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.SetMinimumLevel(options.MinimumLevel);
        return builder.AddSerilog(CreateLogger(options), dispose: true);
    }

    /// <summary>Створює Serilog-логер; окремий метод, щоб перевіряти запис у файл у тестах.</summary>
    public static Serilog.Core.Logger CreateLogger(FileLoggingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.Directory);

        System.IO.Directory.CreateDirectory(options.Directory);

        // Microsoft/System обмежено до Warning: EF Core на Information пише кожен SQL-запит,
        // а хост — службові повідомлення.
        return new LoggerConfiguration()
            .MinimumLevel.Is(ToSerilogLevel(options.MinimumLevel))
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("System", LogEventLevel.Warning)
            .Enrich.With<UtcTimestampEnricher>()
            .WriteTo.File(
                Path.Combine(options.Directory, FilePrefix + ".log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: options.RetainedFileCount,
                fileSizeLimitBytes: options.FileSizeLimitBytes,
                rollOnFileSizeLimit: true,
                outputTemplate: OutputTemplate,
                formatProvider: System.Globalization.CultureInfo.InvariantCulture)
            .CreateLogger();
    }

    private static LogEventLevel ToSerilogLevel(LogLevel level) => level switch
    {
        LogLevel.Trace => LogEventLevel.Verbose,
        LogLevel.Debug => LogEventLevel.Debug,
        LogLevel.Information => LogEventLevel.Information,
        LogLevel.Warning => LogEventLevel.Warning,
        LogLevel.Error => LogEventLevel.Error,
        _ => LogEventLevel.Fatal,
    };

    /// <summary>Serilog пише локальний час; для логу потрібен UTC, тож додаємо окрему властивість.</summary>
    private sealed class UtcTimestampEnricher : ILogEventEnricher
    {
        public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
            => logEvent.AddPropertyIfAbsent(
                propertyFactory.CreateProperty("UtcTimestamp", logEvent.Timestamp.UtcDateTime));
    }
}

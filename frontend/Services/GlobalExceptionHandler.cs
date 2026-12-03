using System.IO;
using System.Windows;
using Microsoft.Extensions.Logging;

namespace Frontend.Services;

/// <summary>Показує користувачеві повідомлення про помилку. Через інтерфейс політику можна тестувати без MessageBox.</summary>
public interface IErrorPresenter
{
    /// <param name="message">Готовий (вже перекладений) текст без технічних деталей.</param>
    /// <param name="critical">true — застосунок зараз закриється.</param>
    void Show(string message, bool critical);
}

public sealed class WpfErrorPresenter : IErrorPresenter
{
    public void Show(string message, bool critical)
    {
        if (critical)
        {
            // Застосунок закривається — показуємо діалог одразу й чекаємо відповіді.
            MessageBox.Show(message, "FocusLab", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        // Некритична помилка: не блокуємо потік, у якому вона сталася (UI, finalizer, пул потоків).
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null)
            MessageBox.Show(message, "FocusLab", MessageBoxButton.OK, MessageBoxImage.Warning);
        else
            dispatcher.BeginInvoke(new Action(() => MessageBox.Show(message, "FocusLab", MessageBoxButton.OK, MessageBoxImage.Warning)));
    }
}

/// <summary>
/// Політика обробки необроблених винятків (UI-потік, будь-який потік, неспостережені Task-и).
/// Кожен обробник: записує виняток у лог (зі стеком), показує зрозуміле повідомлення без ex.Message і стеку,
/// для некритичних помилок застосунок продовжує працювати, для критичних — завершується контрольовано.
/// </summary>
public sealed class GlobalExceptionHandler
{
    public const string RecoverableMessage =
        "Сталася неочікувана помилка. Застосунок продовжує роботу, подробиці записано в журнал.";

    public const string CriticalMessage =
        "Сталася критична помилка, застосунок буде закрито. Подробиці записано в журнал.";

    /// <summary>Однакову помилку не показуємо повторно протягом цього часу (захист від лавини діалогів).</summary>
    public static readonly TimeSpan DuplicateWindow = TimeSpan.FromSeconds(10);

    /// <summary>Не більше стількох діалогів за <see cref="BurstWindow"/>; решта помилок лише пишуться в лог.</summary>
    public const int MaxDialogsPerBurst = 3;

    public static readonly TimeSpan BurstWindow = TimeSpan.FromSeconds(30);

    private readonly Func<ILogger?> _logger;
    private readonly IErrorPresenter _presenter;
    private readonly ILocalizer _localizer;
    private readonly Action<int> _shutdown;
    private readonly Action _flushLogs;
    private readonly string? _fallbackLogPath;
    private readonly Func<DateTimeOffset> _now;
    private readonly object _sync = new();
    private readonly Dictionary<string, DateTimeOffset> _lastShown = new(StringComparer.Ordinal);
    private readonly Queue<DateTimeOffset> _recentDialogs = new();

    /// <param name="logger">Повертає логер або null, поки хост ще не створено.</param>
    /// <param name="shutdown">Контрольоване завершення застосунку з кодом виходу.</param>
    /// <param name="flushLogs">Дописує буфер логера на диск (викликається перед аварійним завершенням).</param>
    /// <param name="fallbackLogPath">Файл для помилок, що сталися до створення логера.</param>
    public GlobalExceptionHandler(
        Func<ILogger?> logger,
        IErrorPresenter presenter,
        ILocalizer localizer,
        Action<int> shutdown,
        Action flushLogs,
        string? fallbackLogPath = null,
        Func<DateTimeOffset>? now = null)
    {
        _logger = logger;
        _presenter = presenter;
        _localizer = localizer;
        _shutdown = shutdown;
        _flushLogs = flushLogs;
        _fallbackLogPath = fallbackLogPath;
        _now = now ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// Критичні винятки, після яких стан процесу ненадійний. Перевіряються й вкладені
    /// (<see cref="AggregateException"/>, <see cref="TypeInitializationException"/> тощо).
    /// </summary>
    public static bool IsCritical(Exception? exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is OutOfMemoryException or AccessViolationException or BadImageFormatException
                or InvalidProgramException or InsufficientExecutionStackException or AppDomainUnloadedException)
                return true;

            if (current is AggregateException aggregate && aggregate.InnerExceptions.Any(IsCritical))
                return true;
        }

        return false;
    }

    /// <summary>Dispatcher.UnhandledException (UI-потік). Повертає значення для <c>e.Handled</c>.</summary>
    public bool HandleUiException(Exception exception)
    {
        if (IsCritical(exception))
        {
            Fatal(exception, "UI-потік");
            ShutdownSafely();
            return true;
        }

        Recoverable(exception, "UI-потік");
        return true;
    }

    /// <summary>AppDomain.CurrentDomain.UnhandledException (будь-який потік). Runtime усе одно завершить процес.</summary>
    public void HandleDomainException(object? exceptionObject, bool isTerminating)
    {
        var exception = exceptionObject as Exception
            ?? new InvalidOperationException($"Необроблений виняток нестандартного типу: {exceptionObject}");

        if (isTerminating || IsCritical(exception))
        {
            Fatal(exception, "AppDomain");
            return;
        }

        Recoverable(exception, "AppDomain");
    }

    /// <summary>TaskScheduler.UnobservedTaskException. Після виклику треба зробити <c>e.SetObserved()</c>.</summary>
    public void HandleUnobservedTask(AggregateException exception)
    {
        if (IsCritical(exception))
        {
            Fatal(exception, "Task");
            ShutdownSafely();
            return;
        }

        Recoverable(exception.Flatten(), "Task");
    }

    private void Recoverable(Exception exception, string source)
    {
        Log(LogLevel.Error, exception, source);
        Present(exception, RecoverableMessage, critical: false);
    }

    private void Fatal(Exception exception, string source)
    {
        Log(LogLevel.Critical, exception, source);
        Present(exception, CriticalMessage, critical: true);
        Safely(_flushLogs);
    }

    private void Present(Exception exception, string message, bool critical)
    {
        if (!critical && !ShouldShowDialog(exception))
            return;

        Safely(() => _presenter.Show(_localizer.Translate(message), critical));
    }

    private bool ShouldShowDialog(Exception exception)
    {
        var now = _now();
        var key = $"{exception.GetType().FullName}|{exception.Message}";

        lock (_sync)
        {
            if (_lastShown.TryGetValue(key, out var shownAt) && now - shownAt < DuplicateWindow)
                return false;

            while (_recentDialogs.Count > 0 && now - _recentDialogs.Peek() >= BurstWindow)
                _recentDialogs.Dequeue();
            if (_recentDialogs.Count >= MaxDialogsPerBurst)
                return false;

            _lastShown[key] = now;
            _recentDialogs.Enqueue(now);
            return true;
        }
    }

    private void Log(LogLevel level, Exception exception, string source)
    {
        var logger = Safely(_logger);
        if (logger is not null)
        {
            Safely(() => logger.Log(level, exception, "Необроблений виняток ({Source})", source));
            return;
        }

        WriteFallback(level, exception, source);
    }

    /// <summary>Логера ще немає (помилка на старті) — пишемо у простий текстовий файл, щоб слід не загубився.</summary>
    private void WriteFallback(LogLevel level, Exception exception, string source)
    {
        if (_fallbackLogPath is null)
            return;

        Safely(() =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_fallbackLogPath)!);
            File.AppendAllText(
                _fallbackLogPath,
                $"{_now():O} [{level}] Необроблений виняток ({source}){Environment.NewLine}{exception}{Environment.NewLine}{Environment.NewLine}");
        });
    }

    private void ShutdownSafely() => Safely(() => _shutdown(1));

    // Обробник помилок сам не має кидати винятків: інакше Windows покаже стандартне вікно збою.
    private static void Safely(Action action)
    {
        try
        {
            action();
        }
        catch
        {
            // Нічого більше зробити не можна.
        }
    }

    private static T? Safely<T>(Func<T?> func)
    {
        try
        {
            return func();
        }
        catch
        {
            return default;
        }
    }
}

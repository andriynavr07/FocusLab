using System.IO;
using FluentAssertions;
using Frontend.Services;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace FocusLab.Frontend.Tests;

public class GlobalExceptionHandlerTests : IDisposable
{
    private readonly CollectingLogger _logger = new();
    private readonly IErrorPresenter _presenter = Substitute.For<IErrorPresenter>();
    private readonly List<int> _shutdownCodes = [];
    private int _flushCount;
    private DateTimeOffset _now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    private readonly string _tempDirectory = Path.Combine(Path.GetTempPath(), "focuslab-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
            Directory.Delete(_tempDirectory, recursive: true);
    }

    private GlobalExceptionHandler CreateHandler(
        ILocalizer? localizer = null, ILogger? logger = null, bool noLogger = false, string? fallbackLogPath = null)
        => new(
            logger: () => noLogger ? null : logger ?? _logger,
            presenter: _presenter,
            localizer: localizer ?? TestLocalizers.Ukrainian,
            shutdown: _shutdownCodes.Add,
            flushLogs: () => _flushCount++,
            fallbackLogPath: fallbackLogPath,
            now: () => _now);

    // ───── 1. UI-потік (DispatcherUnhandledException) ─────

    [Fact]
    public void Ui_exception_is_logged_with_stack_and_the_app_keeps_running()
    {
        var error = new InvalidOperationException("db is down");

        var handled = CreateHandler().HandleUiException(error);

        handled.Should().BeTrue("e.Handled = true не дає WPF закрити застосунок");
        _logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Error && e.Exception == error);
        _shutdownCodes.Should().BeEmpty();
        _flushCount.Should().Be(0);
    }

    [Fact]
    public void Ui_exception_shows_a_friendly_message_without_technical_details()
    {
        var error = new InvalidOperationException("SQLite Error 5: 'database is locked' at Foo.Bar()");

        CreateHandler().HandleUiException(error);

        _presenter.Received(1).Show(GlobalExceptionHandler.RecoverableMessage, false);
        var shown = (string)_presenter.ReceivedCalls().Single().GetArguments()[0]!;
        shown.Should().NotContain(error.Message).And.NotContain("SQLite").And.NotContain(" at ");
    }

    [Fact]
    public void Message_is_shown_in_the_current_ui_language()
    {
        CreateHandler(TestLocalizers.English).HandleUiException(new InvalidOperationException("boom"));

        var shown = (string)_presenter.ReceivedCalls().Single().GetArguments()[0]!;
        shown.Should().Be("An unexpected error occurred. The app keeps running; details were written to the log.");
    }

    [Fact]
    public void Critical_ui_exception_is_logged_as_critical_and_shuts_the_app_down_in_a_controlled_way()
    {
        var error = new OutOfMemoryException();

        var handled = CreateHandler().HandleUiException(error);

        handled.Should().BeTrue();
        _logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Critical && e.Exception == error);
        _presenter.Received(1).Show(GlobalExceptionHandler.CriticalMessage, true);
        _flushCount.Should().Be(1);
        _shutdownCodes.Should().Equal(1);
    }

    // ───── 2. AppDomain.UnhandledException ─────

    [Fact]
    public void Terminating_domain_exception_is_logged_as_critical_and_the_logs_are_flushed()
    {
        var error = new InvalidOperationException("worker thread died");

        CreateHandler().HandleDomainException(error, isTerminating: true);

        _logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Critical && e.Exception == error);
        _presenter.Received(1).Show(GlobalExceptionHandler.CriticalMessage, true);
        _flushCount.Should().Be(1);
        _shutdownCodes.Should().BeEmpty("процес завершує сам runtime");
    }

    [Fact]
    public void Non_exception_domain_object_is_still_logged()
    {
        CreateHandler().HandleDomainException("just a string", isTerminating: true);

        _logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Critical && e.Exception != null);
    }

    // ───── 3. TaskScheduler.UnobservedTaskException ─────

    [Fact]
    public void Unobserved_task_exception_is_logged_and_the_app_keeps_running()
    {
        var error = new AggregateException(new InvalidOperationException("background job failed"));

        CreateHandler().HandleUnobservedTask(error);

        _logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Error);
        _presenter.Received(1).Show(GlobalExceptionHandler.RecoverableMessage, false);
        _shutdownCodes.Should().BeEmpty();
    }

    [Fact]
    public void Critical_unobserved_task_exception_shuts_the_app_down()
    {
        var error = new AggregateException(new OutOfMemoryException());

        CreateHandler().HandleUnobservedTask(error);

        _logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Critical);
        _shutdownCodes.Should().Equal(1);
    }

    // ───── критичність ─────

    [Fact]
    public void Ordinary_exceptions_are_not_critical()
    {
        GlobalExceptionHandler.IsCritical(new InvalidOperationException()).Should().BeFalse();
        GlobalExceptionHandler.IsCritical(new IOException()).Should().BeFalse();
        GlobalExceptionHandler.IsCritical(null).Should().BeFalse();
    }

    [Fact]
    public void Critical_exceptions_are_detected_even_when_wrapped()
    {
        GlobalExceptionHandler.IsCritical(new AccessViolationException()).Should().BeTrue();
        GlobalExceptionHandler.IsCritical(new InvalidOperationException("outer", new OutOfMemoryException())).Should().BeTrue();
        GlobalExceptionHandler.IsCritical(
            new AggregateException(new IOException(), new OutOfMemoryException())).Should().BeTrue();
    }

    // ───── захист від лавини діалогів ─────

    [Fact]
    public void The_same_error_is_not_shown_twice_in_a_row_but_every_occurrence_is_logged()
    {
        var handler = CreateHandler();

        for (var i = 0; i < 5; i++)
            handler.HandleUiException(new InvalidOperationException("binding failed"));

        _presenter.ReceivedWithAnyArgs(1).Show(default!, default);
        _logger.Entries.Should().HaveCount(5);
    }

    [Fact]
    public void The_same_error_is_shown_again_after_the_duplicate_window()
    {
        var handler = CreateHandler();
        handler.HandleUiException(new InvalidOperationException("binding failed"));

        _now += GlobalExceptionHandler.DuplicateWindow + TimeSpan.FromSeconds(1);
        handler.HandleUiException(new InvalidOperationException("binding failed"));

        _presenter.ReceivedWithAnyArgs(2).Show(default!, default);
    }

    [Fact]
    public void Different_errors_are_limited_to_a_few_dialogs_per_burst()
    {
        var handler = CreateHandler();

        for (var i = 0; i < 10; i++)
            handler.HandleUiException(new InvalidOperationException("failure " + i));

        _presenter.ReceivedWithAnyArgs(GlobalExceptionHandler.MaxDialogsPerBurst).Show(default!, default);
        _logger.Entries.Should().HaveCount(10);
    }

    [Fact]
    public void Critical_errors_are_never_suppressed()
    {
        var handler = CreateHandler();
        for (var i = 0; i < 10; i++)
            handler.HandleUiException(new InvalidOperationException("failure " + i));

        handler.HandleUiException(new OutOfMemoryException());

        _presenter.Received(1).Show(GlobalExceptionHandler.CriticalMessage, true);
        _shutdownCodes.Should().Equal(1);
    }

    // ───── стійкість самого обробника ─────

    [Fact]
    public void Handler_never_throws_even_if_the_presenter_and_logger_fail()
    {
        _presenter.When(p => p.Show(Arg.Any<string>(), Arg.Any<bool>())).Do(_ => throw new InvalidOperationException("dialog failed"));
        var handler = CreateHandler(logger: new ThrowingLogger());

        var act = () =>
        {
            handler.HandleUiException(new InvalidOperationException("boom"));
            handler.HandleUiException(new OutOfMemoryException());
            handler.HandleDomainException(new InvalidOperationException("boom"), true);
            handler.HandleUnobservedTask(new AggregateException(new InvalidOperationException("boom")));
        };

        act.Should().NotThrow();
    }

    [Fact]
    public void Errors_before_the_logger_exists_go_to_the_fallback_file()
    {
        var path = Path.Combine(_tempDirectory, "startup-errors.log");

        CreateHandler(noLogger: true, fallbackLogPath: path).HandleUiException(new InvalidOperationException("startup failed"));

        File.ReadAllText(path).Should().Contain("startup failed").And.Contain("InvalidOperationException");
        _presenter.Received(1).Show(GlobalExceptionHandler.RecoverableMessage, false);
    }

    // ───── переклади ─────

    [Theory]
    [InlineData(GlobalExceptionHandler.RecoverableMessage)]
    [InlineData(GlobalExceptionHandler.CriticalMessage)]
    [InlineData("Не вдалося відкрити робочу область")]
    public void Error_messages_have_an_english_translation(string message)
        => UiPreferences.TranslateTo("English", message).Should().NotBe(message);

    // ───── допоміжні логери ─────

    private sealed class CollectingLogger : ILogger
    {
        public List<(LogLevel Level, Exception? Exception, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, exception, formatter(state, exception)));
    }

    private sealed class ThrowingLogger : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
            => throw new IOException("disk full");
    }
}

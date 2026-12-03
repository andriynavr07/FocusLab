using System.ComponentModel;
using System.Data.Common;
using System.IO;
using System.Text.Json;
using FluentAssertions;
using FocusLab.Application.Abstractions;
using FocusLab.Application.Dto;
using FocusLab.Application.Focus;
using Frontend.Services;
using Frontend.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FocusLab.Frontend.Tests;

/// <summary>
/// #119: помилки сервісів і UI. Користувач бачить зрозуміле повідомлення без ex.Message,
/// подробиці йдуть у лог, а ViewModel-і показують діалоги через IDialogService (без MessageBox).
/// </summary>
public sealed class ErrorHandlingTests : IDisposable
{
    private const int TaskId = 42;
    private const string TechnicalDbText = "SQLite Error 5: 'database is locked'";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "focuslab-tests-" + Guid.NewGuid().ToString("N"));
    private readonly IAuthService _auth = Substitute.For<IAuthService>();
    private readonly IDialogService _dialogs = Substitute.For<IDialogService>();
    private readonly IFilePickerService _picker = Substitute.For<IFilePickerService>();
    private readonly IProcessLauncher _launcher = Substitute.For<IProcessLauncher>();
    private readonly FakeClock _clock = new(new DateTime(2026, 12, 3, 12, 0, 0));
    private readonly TaskBoardStore _store;
    private readonly TimerViewModel _timer;

    public ErrorHandlingTests()
    {
        Directory.CreateDirectory(_dir);
        _store = new TaskBoardStore(
            Substitute.For<ITaskService>(),
            _dialogs,
            _clock,
            new TaskAttachmentStore(Path.Combine(_dir, "attachments.json")),
            TestLocalizers.Ukrainian);

        var settings = Substitute.For<IFocusSettingsProvider>();
        settings.Current.Returns(new FocusSettings());
        _timer = new TimerViewModel(Substitute.For<IFocusTimerService>(), settings, _store);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
            await Task.Delay(20);
    }

    private string CreateFile(string name, int sizeBytes = 10)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, new byte[sizeBytes]);
        return path;
    }

    private DashboardViewModel CreateDashboardWithOpenTask(Func<string, long>? fileSize = null)
    {
        _store.Rows.Add(new TaskRow(_clock, _store.Localizer) { Id = TaskId, Title = "Задача", DueDate = _clock.Today.AddHours(18) });

        var catalog = Substitute.For<ICatalogService>();
        catalog.GetTagsAsync().Returns(new List<TagDto>());
        var dashboard = new DashboardViewModel(
            _store, _timer, Substitute.For<IActivityService>(), catalog, _picker, _launcher, fileSize: fileSize);

        var card = dashboard.Columns.SelectMany(column => column.Tasks).Single(task => task.Row.Id == TaskId);
        card.OpenCommand.Execute(null);
        return dashboard;
    }

    // ───── повідомлення: що бачить користувач ─────

    public static IEnumerable<object[]> ExceptionCases()
    {
        yield return [new FakeDbException(TechnicalDbText), UserErrorMessages.Database];
        yield return [new DbUpdateException("save failed", new FakeDbException(TechnicalDbText)), UserErrorMessages.Database];
        yield return [new InvalidOperationException("wrapper", new FakeDbException(TechnicalDbText)), UserErrorMessages.Database];
        yield return [new FileNotFoundException("Could not find file 'C:\\secret\\a.txt'."), UserErrorMessages.FileNotFound];
        yield return [new DirectoryNotFoundException("Could not find a part of the path 'C:\\secret'."), UserErrorMessages.FileNotFound];
        yield return [new UnauthorizedAccessException("Access to the path 'C:\\secret' is denied."), UserErrorMessages.AccessDenied];
        yield return [new IOException("There is not enough space on the disk."), UserErrorMessages.FileIo];
        yield return [new JsonException("'}' is invalid after a property name."), UserErrorMessages.CorruptFile];
        yield return [new Win32Exception(1155), UserErrorMessages.NoApplication];
        yield return [new Win32Exception(2), UserErrorMessages.FileNotFound];
        yield return [new Win32Exception(5), UserErrorMessages.AccessDenied];
        yield return [new KeyNotFoundException("Задачу з Id=5 не знайдено."), UserErrorMessages.RecordNotFound];
        yield return [new InvalidOperationException("Sequence contains no elements"), UserErrorMessages.Unexpected];
        yield return [new ArgumentNullException("secretParameter"), UserErrorMessages.Unexpected];
    }

    [Theory]
    [MemberData(nameof(ExceptionCases))]
    public void Technical_errors_become_friendly_text_without_the_original_message(Exception exception, string expected)
    {
        var text = UserErrorMessages.DescribeSource(exception);

        text.Should().Be(expected);
        text.Should().NotContain(exception.Message);
    }

    [Fact]
    public void Validation_errors_keep_their_own_text_without_the_parameter_suffix()
    {
        var error = new ArgumentException("Назва задачі не може бути порожньою.", "title");

        UserErrorMessages.DescribeSource(error).Should().Be("Назва задачі не може бути порожньою.");
    }

    [Fact]
    public void Message_is_translated_to_the_current_language()
    {
        UserErrorMessages.Describe(new FakeDbException(TechnicalDbText), TestLocalizers.English)
            .Should().Be("The database is unavailable or locked. Close other programs that use it and try again.");
    }

    [Theory]
    [InlineData(UserErrorMessages.Database)]
    [InlineData(UserErrorMessages.FileNotFound)]
    [InlineData(UserErrorMessages.AccessDenied)]
    [InlineData(UserErrorMessages.FileIo)]
    [InlineData(UserErrorMessages.CorruptFile)]
    [InlineData(UserErrorMessages.NoApplication)]
    [InlineData(UserErrorMessages.RecordNotFound)]
    [InlineData("Не вдалося експортувати дані")]
    [InlineData("Не вдалося прочитати налаштування вигляду")]
    [InlineData("Не вдалося зберегти налаштування вигляду")]
    public void Error_texts_have_an_english_translation(string text)
        => UiPreferences.TranslateTo("English", text).Should().NotBe(text);

    // ───── БД недоступна/заблокована: вхід і реєстрація ─────

    [Fact]
    public async Task Login_database_error_shows_a_friendly_message_and_logs_the_details()
    {
        _auth.LoginAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new FakeDbException(TechnicalDbText));
        var logger = new ListLogger<LoginViewModel>();
        var viewModel = new LoginViewModel(_auth, () => { }, TestLocalizers.Ukrainian, _dialogs, logger)
        {
            Email = "andriy@example.com",
            Password = "secret1"
        };

        viewModel.LoginCommand.Execute(null);
        await WaitUntilAsync(() => viewModel.ErrorMessage.Length > 0);

        viewModel.ErrorMessage.Should().Be(UserErrorMessages.Database);
        viewModel.ErrorMessage.Should().NotContain("SQLite");
        logger.Entries.Should().ContainSingle(entry => entry.Level == LogLevel.Error && entry.Exception is FakeDbException);
    }

    [Fact]
    public async Task Register_database_error_shows_a_friendly_message_in_english_too()
    {
        _auth.RegisterAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new FakeDbException(TechnicalDbText));
        var logger = new ListLogger<RegisterViewModel>();
        var viewModel = new RegisterViewModel(_auth, TestLocalizers.English, logger)
        {
            Name = "Andriy",
            Email = "andriy@example.com",
            Password = "secret1",
            ConfirmPassword = "secret1"
        };

        viewModel.RegisterCommand.Execute(null);
        await WaitUntilAsync(() => viewModel.ErrorMessage.Length > 0);

        viewModel.ErrorMessage.Should().StartWith("The database is unavailable").And.NotContain("SQLite");
        logger.Entries.Should().ContainSingle(entry => entry.Level == LogLevel.Error);
    }

    [Fact]
    public void Forgot_password_info_goes_through_the_dialog_service()
    {
        var viewModel = new LoginViewModel(_auth, () => { }, TestLocalizers.Ukrainian, _dialogs);

        viewModel.ForgotPasswordCommand.Execute(null);

        _dialogs.Received(1).ShowInfo(Arg.Any<string>(), Arg.Any<string>());
    }

    // ───── налаштування: підтримка, експорт ─────

    [Fact]
    public void Settings_support_link_without_a_browser_shows_a_dialog_instead_of_raw_message_box()
    {
        _launcher.When(launcher => launcher.Open(SettingsViewModel.SupportUrl)).Do(_ => throw new Win32Exception(1155));
        var settings = new SettingsViewModel(_timer, _auth, _picker, _launcher, _store.Localizer, _dialogs);

        settings.OpenSupportCommand.Execute(null);

        _dialogs.Received(1).ShowError("Не вдалося відкрити підтримку", Arg.Is<Exception>(error => error is Win32Exception));
    }

    [Fact]
    public void Settings_export_write_failure_is_reported_and_does_not_crash()
    {
        _picker.PickSaveFile(Arg.Any<string>(), Arg.Any<string>()).Returns(Path.Combine(_dir, "no-such-folder", "settings.json"));
        var settings = new SettingsViewModel(_timer, _auth, _picker, _launcher, _store.Localizer, _dialogs);

        var act = () => settings.ExportCommand.Execute(null);

        act.Should().NotThrow();
        _dialogs.Received(1).ShowError("Не вдалося експортувати дані", Arg.Any<Exception>());
    }

    // ───── вкладення: файл зник, немає програми ─────

    [Fact]
    public void Opening_an_attachment_whose_file_was_deleted_shows_a_dialog()
    {
        var file = CreateFile("plan.docx");
        _picker.PickFiles().Returns(new[] { file });
        var dashboard = CreateDashboardWithOpenTask();
        dashboard.AttachFileCommand.Execute(null);
        File.Delete(file);
        _launcher.When(launcher => launcher.Open(file)).Do(_ => throw new FileNotFoundException("gone", file));

        dashboard.OpenAttachmentCommand.Execute(dashboard.Files.Single());

        _dialogs.Received(1).ShowError("Не вдалося відкрити", Arg.Is<Exception>(error => error is FileNotFoundException));
    }

    [Fact]
    public void Opening_an_attachment_without_an_associated_application_shows_a_dialog()
    {
        var file = CreateFile("data.xyz");
        _picker.PickFiles().Returns(new[] { file });
        var dashboard = CreateDashboardWithOpenTask();
        dashboard.AttachFileCommand.Execute(null);
        _launcher.When(launcher => launcher.Open(file)).Do(_ => throw new Win32Exception(1155));

        dashboard.OpenAttachmentCommand.Execute(dashboard.Files.Single());

        _dialogs.Received(1).ShowError("Не вдалося відкрити", Arg.Is<Exception>(error => error is Win32Exception));
    }

    [Fact]
    public void Attaching_a_file_deleted_between_picking_and_reading_does_not_crash_and_keeps_other_files()
    {
        var kept = CreateFile("kept.txt");
        var gone = CreateFile("gone.txt");
        _picker.PickFiles().Returns(new[] { gone, kept });
        var dashboard = CreateDashboardWithOpenTask(path =>
            path == gone ? throw new FileNotFoundException("deleted in the meantime", path) : 10);

        var act = () => dashboard.AttachFileCommand.Execute(null);

        act.Should().NotThrow();
        dashboard.Files.Select(file => file.Model.Name).Should().Equal("kept.txt");
        _dialogs.Received(1).ShowError("Не вдалося додати вкладення", Arg.Is<Exception>(error => error is FileNotFoundException));
    }

    [Fact]
    public void Shell_launcher_reports_a_missing_file_and_folder_before_starting_a_process()
    {
        var launcher = new ShellProcessLauncher();

        var openFile = () => launcher.Open(Path.Combine(_dir, "missing.docx"));
        var openFolder = () => launcher.Open(Path.Combine(_dir, "missing-folder"));

        openFile.Should().Throw<FileNotFoundException>();
        openFolder.Should().Throw<FileNotFoundException>();
    }

    // ───── допоміжні типи ─────

    private sealed class FakeDbException(string message) : DbException(message);

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, Exception? Exception)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, exception));
    }
}

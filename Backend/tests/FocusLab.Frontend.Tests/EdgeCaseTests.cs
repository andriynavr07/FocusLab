using System.IO;
using FluentAssertions;
using FocusLab.Application.Abstractions;
using FocusLab.Application.Focus;
using Frontend.Services;
using Frontend.ViewModels;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FocusLab.Frontend.Tests;

/// <summary>
/// #131: крайні випадки — закриття застосунку під час фокус-сесії (три варіанти діалогу)
/// і запуск фокусу для задачі, яка ще не отримала Id з БД.
/// </summary>
public sealed class EdgeCaseTests
{
    private readonly IFocusTimerService _timer = Substitute.For<IFocusTimerService>();
    private readonly IDialogService _dialogs = Substitute.For<IDialogService>();

    private AppCloseGuard CreateGuard() => new(_timer, _dialogs, TestLocalizers.Ukrainian);

    private void ActiveSession() => _timer.HasActiveSession.Returns(true);

    private void Answer(DialogChoice choice)
        => _dialogs.AskYesNoCancel(Arg.Any<string>(), Arg.Any<string>()).Returns(choice);

    // ───── закриття під час активної сесії ─────

    [Fact]
    public async Task Without_an_active_or_unsaved_session_the_window_closes_without_questions()
    {
        var guard = CreateGuard();

        guard.NeedsConfirmation.Should().BeFalse();
        (await guard.ConfirmCloseAsync()).Should().BeTrue();
        _dialogs.DidNotReceiveWithAnyArgs().AskYesNoCancel(default!, default!);
    }

    [Fact]
    public async Task Yes_saves_the_session_as_interrupted_and_closes()
    {
        ActiveSession();
        Answer(DialogChoice.Yes);

        var canClose = await CreateGuard().ConfirmCloseAsync();

        canClose.Should().BeTrue();
        await _timer.Received(1).StopAsync(true);
        _dialogs.Received(1).AskYesNoCancel(AppCloseGuard.ActiveSessionQuestion, "FocusLab");
    }

    [Fact]
    public async Task No_closes_without_saving_the_session()
    {
        ActiveSession();
        Answer(DialogChoice.No);

        var canClose = await CreateGuard().ConfirmCloseAsync();

        canClose.Should().BeTrue();
        await _timer.Received(1).StopAsync(false);
    }

    [Fact]
    public async Task Cancel_keeps_the_app_open_and_the_session_running()
    {
        ActiveSession();
        Answer(DialogChoice.Cancel);

        var canClose = await CreateGuard().ConfirmCloseAsync();

        canClose.Should().BeFalse();
        await _timer.DidNotReceiveWithAnyArgs().StopAsync(default);
    }

    [Fact]
    public async Task Yes_when_the_database_write_fails_keeps_the_app_open_so_the_session_is_not_lost()
    {
        ActiveSession();
        Answer(DialogChoice.Yes);
        _timer.PendingUnsavedSessions.Returns(1);

        var canClose = await CreateGuard().ConfirmCloseAsync();

        canClose.Should().BeFalse();
        _dialogs.Received(1).ShowWarning(AppCloseGuard.InterruptedSaveFailedMessage, "FocusLab");
    }

    [Fact]
    public async Task Stop_failure_keeps_the_app_open_and_shows_a_message()
    {
        ActiveSession();
        Answer(DialogChoice.No);
        _timer.StopAsync(Arg.Any<bool?>()).ThrowsAsync(new IOException("disk"));

        var canClose = await CreateGuard().ConfirmCloseAsync();

        canClose.Should().BeFalse();
        _dialogs.Received(1).ShowWarning(AppCloseGuard.StopFailedMessage, "FocusLab");
    }

    // ───── сесія, яку раніше не вдалося записати ─────

    [Fact]
    public async Task Unsaved_session_Yes_retries_and_closes_when_the_retry_succeeds()
    {
        _timer.PendingUnsavedSessions.Returns(1, 0);
        Answer(DialogChoice.Yes);

        var canClose = await CreateGuard().ConfirmCloseAsync();

        canClose.Should().BeTrue();
        await _timer.Received(1).RetryPendingAsync();
        _dialogs.Received(1).AskYesNoCancel(AppCloseGuard.PendingSessionQuestion, "FocusLab");
    }

    [Fact]
    public async Task Unsaved_session_Yes_keeps_the_app_open_when_the_retry_fails_again()
    {
        _timer.PendingUnsavedSessions.Returns(1);
        Answer(DialogChoice.Yes);

        var canClose = await CreateGuard().ConfirmCloseAsync();

        canClose.Should().BeFalse();
        _dialogs.Received(1).ShowWarning(AppCloseGuard.RetryFailedMessage, "FocusLab");
    }

    [Fact]
    public async Task Unsaved_session_No_closes_without_retrying()
    {
        _timer.PendingUnsavedSessions.Returns(1);
        Answer(DialogChoice.No);

        var canClose = await CreateGuard().ConfirmCloseAsync();

        canClose.Should().BeTrue();
        await _timer.DidNotReceive().RetryPendingAsync();
    }

    [Theory]
    [InlineData(AppCloseGuard.ActiveSessionQuestion)]
    [InlineData(AppCloseGuard.PendingSessionQuestion)]
    [InlineData(AppCloseGuard.RetryFailedMessage)]
    [InlineData(AppCloseGuard.InterruptedSaveFailedMessage)]
    [InlineData(AppCloseGuard.StopFailedMessage)]
    public void Close_dialog_texts_have_an_english_translation(string text)
        => UiPreferences.TranslateTo("English", text).Should().NotBe(text);

    // ───── фокус для задачі без Id ─────

    [Fact]
    public void Starting_focus_for_a_task_that_is_still_being_saved_shows_a_hint_and_does_not_start_the_timer()
    {
        var store = new TaskBoardStore(
            Substitute.For<ITaskService>(), _dialogs, new FakeClock(new DateTime(2026, 12, 9, 12, 0, 0)),
            new TaskAttachmentStore(), TestLocalizers.Ukrainian);
        var settings = Substitute.For<IFocusSettingsProvider>();
        settings.Current.Returns(new FocusSettings());
        var timerPage = new TimerViewModel(_timer, settings, store);
        var unsaved = new TaskRow(store.Clock, TestLocalizers.Ukrainian) { Title = "Щойно створена" };

        timerPage.StartFocusFor(unsaved);

        _dialogs.Received(1).ShowInfo(Arg.Is<string>(m => m.Contains("ще зберігається")), Arg.Any<string>());
        _timer.DidNotReceiveWithAnyArgs().Start(default);
        _timer.DidNotReceiveWithAnyArgs().SelectTask(default);
        timerPage.Dispose();
    }
}

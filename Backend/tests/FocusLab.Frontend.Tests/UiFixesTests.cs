using System.Globalization;
using System.IO;
using System.Windows.Media;
using FluentAssertions;
using FocusLab.Application.Abstractions;
using FocusLab.Application.Dto;
using FocusLab.Application.Focus;
using Frontend.Converters;
using Frontend.Services;
using Frontend.ViewModels;
using NSubstitute;
using Xunit;

namespace FocusLab.Frontend.Tests;

/// <summary>
/// #134–#140: посилання-вкладення, лічильник «Ресурси», підпис «Фокус N хв», кільце таймера
/// й переклади, яких не вистачало в EN-режимі.
/// </summary>
public sealed class UiFixesTests : IDisposable
{
    private const int TaskId = 7;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "focuslab-uifix-" + Guid.NewGuid().ToString("N"));
    private readonly FakeClock _clock = new(new DateTime(2026, 12, 10, 12, 0, 0));
    private readonly ITaskService _service = Substitute.For<ITaskService>();

    public UiFixesTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    private (TaskBoardStore Store, TimerViewModel Timer, DashboardViewModel Dashboard) Create(
        ILocalizer? localizer = null, int focusMinutes = 25)
    {
        var store = new TaskBoardStore(
            _service,
            Substitute.For<IDialogService>(),
            _clock,
            new TaskAttachmentStore(Path.Combine(_dir, "attachments.json")),
            localizer ?? TestLocalizers.Ukrainian);

        var settings = Substitute.For<IFocusSettingsProvider>();
        settings.Current.Returns(new FocusSettings { FocusMinutes = focusMinutes });
        var timer = new TimerViewModel(Substitute.For<IFocusTimerService>(), settings, store);

        store.Rows.Add(new TaskRow(_clock, store.Localizer) { Id = TaskId, Title = "Задача", DueDate = _clock.Today.AddHours(18) });

        var catalog = Substitute.For<ICatalogService>();
        catalog.GetTagsAsync().Returns(new List<TagDto>());
        var dashboard = new DashboardViewModel(
            store, timer, Substitute.For<IActivityService>(), catalog,
            Substitute.For<IFilePickerService>(), Substitute.For<IProcessLauncher>());

        dashboard.Columns.SelectMany(column => column.Tasks).Single(task => task.Row.Id == TaskId)
            .OpenCommand.Execute(null);
        return (store, timer, dashboard);
    }

    // ───── #134: посилання ─────

    [Fact]
    public void AttachLink_AddsValidLink_AndClosesInput()
    {
        var (store, _, dashboard) = Create();
        dashboard.ToggleLinkInputCommand.Execute(null);
        dashboard.NewLinkUrl = "  https://docs.example.com/page  ";

        dashboard.AttachLinkCommand.Execute(null);

        var stored = store.Attachments.GetFor(TaskId).Single();
        stored.Kind.Should().Be(AttachmentKind.Link);
        stored.Target.Should().Be("https://docs.example.com/page");
        stored.Name.Should().Be("docs.example.com");
        dashboard.Links.Should().ContainSingle();
        dashboard.HasLinks.Should().BeTrue();
        dashboard.IsLinkInputOpen.Should().BeFalse();
        dashboard.NewLinkUrl.Should().BeEmpty();
        dashboard.LinkError.Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("example.com")]
    [InlineData("ftp://example.com")]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///C:/Windows/system32/cmd.exe")]
    public void AttachLink_InvalidAddress_ShowsErrorAndAddsNothing(string url)
    {
        var (store, _, dashboard) = Create();
        dashboard.ToggleLinkInputCommand.Execute(null);
        dashboard.NewLinkUrl = url;

        dashboard.AttachLinkCommand.Execute(null);

        dashboard.LinkError.Should().NotBeNullOrEmpty();
        dashboard.IsLinkInputOpen.Should().BeTrue("введене значення не втрачається, щоб його можна було виправити");
        store.Attachments.GetFor(TaskId).Should().BeEmpty();
        dashboard.Links.Should().BeEmpty();
    }

    [Fact]
    public void AttachLink_ErrorIsTranslated_InEnglish()
    {
        var (_, _, dashboard) = Create(TestLocalizers.English);
        dashboard.NewLinkUrl = "ftp://example.com";

        dashboard.AttachLinkCommand.Execute(null);

        dashboard.LinkError.Should().Be("Only http:// or https:// links are allowed.");
    }

    [Fact]
    public void EditingTheAddress_ClearsTheError()
    {
        var (_, _, dashboard) = Create();
        dashboard.NewLinkUrl = "oops";
        dashboard.AttachLinkCommand.Execute(null);
        dashboard.LinkError.Should().NotBeEmpty();

        dashboard.NewLinkUrl = "https://example.com";

        dashboard.LinkError.Should().BeEmpty();
    }

    [Fact]
    public void ToggleLinkInput_OpensAndClosesAndClearsTheDraft()
    {
        var (_, _, dashboard) = Create();

        dashboard.ToggleLinkInputCommand.Execute(null);
        dashboard.IsLinkInputOpen.Should().BeTrue();
        dashboard.NewLinkUrl = "https://example.com";

        dashboard.ToggleLinkInputCommand.Execute(null);

        dashboard.IsLinkInputOpen.Should().BeFalse();
        dashboard.NewLinkUrl.Should().BeEmpty();
    }

    [Fact]
    public void Translations_ForRemovedProjectsUi_AreGone()
    {
        var english = TestLocalizers.English;

        foreach (var key in new[] { "Проєкти", "ПРОЄКТ", "Новий проєкт", "Без проєкту", "Усі проєкти" })
            english.Translate(key).Should().Be(key, "перекладів для прибраного UI проєктів не лишилось (#134)");
    }

    // ───── #135: «Ресурси: N» ─────

    [Fact]
    public void ResourceCount_FollowsAttachmentAddAndRemove()
    {
        var (store, _, _) = Create();
        var row = store.Rows.Single();
        var first = new TaskAttachment { TaskId = TaskId, Kind = AttachmentKind.Link, Name = "a", Target = "https://a.example" };
        var second = new TaskAttachment { TaskId = TaskId, Kind = AttachmentKind.Link, Name = "b", Target = "https://b.example" };

        store.Attachments.Add(first);
        row.ResourceCount.Should().Be(1);

        store.Attachments.Add(second);
        row.ResourceCount.Should().Be(2);

        store.Attachments.Remove(first.Id);
        row.ResourceCount.Should().Be(1);

        store.Attachments.RemoveForTask(TaskId);
        row.ResourceCount.Should().Be(0);
    }

    [Fact]
    public void ResourceCount_IgnoresAttachmentsOfOtherTasks()
    {
        var (store, _, _) = Create();

        store.Attachments.Add(new TaskAttachment { TaskId = 999, Kind = AttachmentKind.Link, Name = "x", Target = "https://x.example" });

        store.Rows.Single().ResourceCount.Should().Be(0);
    }

    [Fact]
    public async Task ResourceCount_IsFilledWhenTasksAreLoaded()
    {
        var (store, _, _) = Create();
        store.Attachments.Add(new TaskAttachment { TaskId = 15, Kind = AttachmentKind.Link, Name = "a", Target = "https://a.example" });
        store.Attachments.Add(new TaskAttachment { TaskId = 15, Kind = AttachmentKind.Link, Name = "b", Target = "https://b.example" });
        _service.GetAllAsync(Arg.Any<CancellationToken>()).Returns(new List<TaskDto>
        {
            new() { Id = 15, Title = "Із вкладеннями", CreatedAt = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc) },
            new() { Id = 16, Title = "Без вкладень", CreatedAt = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc) }
        });

        await store.LoadAsync();

        store.Rows.Single(r => r.Id == 15).ResourceCount.Should().Be(2);
        store.Rows.Single(r => r.Id == 16).ResourceCount.Should().Be(0);
    }

    [Fact]
    public void BoardCard_RaisesPropertyChanged_WhenAttachmentsChange()
    {
        var (store, _, dashboard) = Create();
        var card = dashboard.Columns.SelectMany(column => column.Tasks).Single();
        var raised = new List<string?>();
        card.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        store.Attachments.Add(new TaskAttachment { TaskId = TaskId, Kind = AttachmentKind.Link, Name = "a", Target = "https://a.example" });

        raised.Should().Contain(nameof(DashboardTask.ResourceCount));
        card.ResourceCount.Should().Be(1);
    }

    // ───── #138: підпис «Фокус N хв» ─────

    [Fact]
    public void StartTaskFocusText_UsesFocusMinutesFromSettings()
    {
        var (_, _, dashboard) = Create(focusMinutes: 40);

        dashboard.StartTaskFocusText.Should().Be("Фокус 40 хв");
    }

    [Fact]
    public void StartTaskFocusText_FollowsTheWorkDuration()
    {
        var (_, timer, dashboard) = Create();
        var raised = new List<string?>();
        dashboard.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        timer.WorkMinutes = 50;

        dashboard.StartTaskFocusText.Should().Be("Фокус 50 хв");
        raised.Should().Contain(nameof(DashboardViewModel.StartTaskFocusText));
    }

    [Fact]
    public void StartTaskFocusText_IsTranslated_InEnglish()
    {
        var (_, _, dashboard) = Create(TestLocalizers.English, focusMinutes: 25);

        dashboard.StartTaskFocusText.Should().Be("Focus for 25 min");
    }

    // ───── #136: кільце таймера ─────

    [Theory]
    [InlineData(1.0)]
    [InlineData(0.5)]
    [InlineData(0.0)]
    public void ProgressRing_DashMatchesProgress_ForTheDashboardEllipse(double progress)
    {
        var converter = new ProgressToDashConverter();

        var dashes = (DoubleCollection)converter.Convert(progress, typeof(DoubleCollection), "160;8", CultureInfo.InvariantCulture);

        var circumference = Math.PI * (160 - 8);
        (dashes[0] * 8).Should().BeApproximately(circumference * progress, 1e-6);
        (dashes[1] * 8).Should().BeApproximately(circumference * (1 - progress), 1e-6);
    }

    // ───── #140: переклади ─────

    [Theory]
    [InlineData("Опис не додано", "No description added")]
    [InlineData("Ресурси", "Resources")]
    [InlineData("Оцінка часу", "Time estimate")]
    [InlineData("завдань", "tasks")]
    [InlineData("Натисніть, щоб змінити", "Click to change")]
    [InlineData("Без оцінки часу", "No time estimate")] // раніше словник мав «Немає оцінки часу»: ключі не збігалися
    [InlineData("Фокус-сесію завершено", "Focus session finished")]
    [InlineData("Час для довгої перерви. Ви це заслужили!", "Time for a long break. You earned it!")]
    [InlineData("Час для короткої перерви.", "Time for a short break.")]
    [InlineData("Перерва закінчилась", "Break is over")]
    [InlineData("Повертаємось до роботи.", "Back to work.")]
    [InlineData("Прикріпити файл", "Attach file")]
    [InlineData("Прикріпити папку", "Attach folder")]
    [InlineData("Прикріпити посилання", "Attach link")]
    [InlineData("ФАЙЛИ ТА ПАПКИ", "FILES AND FOLDERS")]
    [InlineData("ЗАКРІПЛЕНІ ПОСИЛАННЯ", "PINNED LINKS")]
    [InlineData("Локальна папка", "Local folder")]
    [InlineData("МБ", "MB")]
    public void English_HasTheTranslation(string source, string expected)
        => TestLocalizers.English.Translate(source).Should().Be(expected);

    [Fact]
    public void AttachmentCountTexts_AreTranslated_InEnglish()
    {
        var (store, _, dashboard) = Create(TestLocalizers.English);
        store.Attachments.Add(new TaskAttachment { TaskId = TaskId, Kind = AttachmentKind.Link, Name = "a", Target = "https://a.example" });
        dashboard.ToggleLinkInputCommand.Execute(null);
        dashboard.NewLinkUrl = "https://b.example";
        dashboard.AttachLinkCommand.Execute(null);

        dashboard.LinksCountText.Should().Be("2 links");
    }
}

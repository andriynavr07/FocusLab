using FluentAssertions;
using FocusLab.Application.Abstractions;
using FocusLab.Application.Dto;
using Frontend.Services;
using Frontend.ViewModels;
using NSubstitute;
using Xunit;

namespace FocusLab.Frontend.Tests;

/// <summary>Теги задачі на картці й у таблиці (#161).</summary>
public class TagChipsTests
{
    private readonly FakeClock _clock = new(new DateTime(2026, 12, 17, 10, 0, 0));
    private readonly TaskBoardStore _store;
    private readonly TasksViewModel _viewModel;

    public TagChipsTests()
    {
        var catalog = Substitute.For<ICatalogService>();
        catalog.GetTagsAsync().Returns(new List<TagDto> { new(1, "Спорт", "#10B981"), new(2, "Навчання", "#3B6EF5") });
        _store = new TaskBoardStore(Substitute.For<ITaskService>(), Substitute.For<IDialogService>(), _clock,
            new TaskAttachmentStore(), TestLocalizers.Ukrainian);
        _viewModel = new TasksViewModel(_store, catalog);
    }

    private async Task WaitForTags()
    {
        for (var i = 0; i < 100 && _viewModel.TagRecords.Count == 0; i++)
            await Task.Delay(10);
        _viewModel.TagRecords.Should().HaveCount(2);
    }

    [Fact]
    public async Task Row_GetsChipsForItsTags_InTagOrder()
    {
        await WaitForTags();
        var row = new TaskRow(_clock, TestLocalizers.Ukrainian) { Title = "Біг", TagIds = [2, 1] };

        _store.Rows.Add(row);

        row.TagChips.Should().Equal(new TagChip("Навчання", "#3B6EF5"), new TagChip("Спорт", "#10B981"));
    }

    [Fact]
    public async Task UnknownTagId_IsSkipped()
    {
        await WaitForTags();
        var row = new TaskRow(_clock, TestLocalizers.Ukrainian) { Title = "Біг", TagIds = [1, 99] };

        _store.Rows.Add(row);

        row.TagChips.Should().Equal(new TagChip("Спорт", "#10B981"));
    }

    [Fact]
    public async Task EditingTagsInForm_UpdatesChips()
    {
        await WaitForTags();
        var row = new TaskRow(_clock, TestLocalizers.Ukrainian) { Title = "Біг", DueDate = _clock.Today.AddHours(18) };
        _store.Rows.Add(row);
        row.TagChips.Should().BeEmpty();

        _viewModel.OpenEditTask(row);
        _viewModel.TaskTagOptions.Single(o => o.Id == 1).IsSelected = true;
        _viewModel.CreateTaskCommand.Execute(null);

        row.TagChips.Should().Equal(new TagChip("Спорт", "#10B981"));
    }
}

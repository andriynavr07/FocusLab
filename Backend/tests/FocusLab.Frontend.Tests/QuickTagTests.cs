using FluentAssertions;
using FocusLab.Application.Abstractions;
using FocusLab.Application.Dto;
using Frontend.Services;
using Frontend.ViewModels;
using NSubstitute;
using Xunit;

namespace FocusLab.Frontend.Tests;

/// <summary>Порожній стан тегів і швидке створення тегу у формі задачі (#161).</summary>
public class QuickTagTests
{
    private readonly ICatalogService _catalog = Substitute.For<ICatalogService>();
    private readonly List<TagDto> _tags = [];
    private readonly TasksViewModel _viewModel;

    public QuickTagTests()
    {
        _catalog.GetTagsAsync().Returns(_ => (IReadOnlyList<TagDto>)_tags.ToList());
        _catalog.SaveTagAsync(Arg.Any<TagDto>()).Returns(call =>
        {
            var tag = call.Arg<TagDto>() with { Id = _tags.Count + 1 };
            _tags.Add(tag);
            return tag;
        });
        var clock = new FakeClock(new DateTime(2026, 12, 17, 10, 0, 0));
        var store = new TaskBoardStore(Substitute.For<ITaskService>(), Substitute.For<IDialogService>(), clock,
            new TaskAttachmentStore(), TestLocalizers.Ukrainian);
        _viewModel = new TasksViewModel(store, _catalog);
    }

    [Fact]
    public void NoTags_HasTaskTagsIsFalse()
    {
        _viewModel.HasTaskTags.Should().BeFalse();
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("Навчання", true)]
    public void CanCreateQuickTag_NeedsName(string name, bool expected)
    {
        _viewModel.QuickTagName = name;

        _viewModel.CanCreateQuickTag.Should().Be(expected);
    }

    [Fact]
    public async Task CreateQuickTag_AddsTagSelectsItAndKeepsEarlierSelection()
    {
        _viewModel.QuickTagName = "Робота";
        _viewModel.CreateQuickTagCommand.Execute(null);
        await WaitUntil(() => _viewModel.TaskTagOptions.Count == 1);

        _viewModel.QuickTagName = "  Навчання  ";
        _viewModel.CreateQuickTagCommand.Execute(null);
        await WaitUntil(() => _viewModel.TaskTagOptions.Count == 2);

        _viewModel.HasTaskTags.Should().BeTrue();
        _viewModel.TaskTagOptions.Select(o => o.Name).Should().Equal("Робота", "Навчання");
        _viewModel.TaskTagOptions.Should().OnlyContain(o => o.IsSelected);
        _viewModel.QuickTagName.Should().BeEmpty();
        _viewModel.QuickTagError.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateQuickTag_ServiceRejects_ShowsErrorAndKeepsName()
    {
        _catalog.SaveTagAsync(Arg.Any<TagDto>())
            .Returns<TagDto>(_ => throw new ArgumentException("Тег із такою назвою вже існує."));
        _viewModel.QuickTagName = "Робота";

        _viewModel.CreateQuickTagCommand.Execute(null);
        await WaitUntil(() => _viewModel.QuickTagError.Length > 0);

        _viewModel.QuickTagError.Should().Contain("вже існує");
        _viewModel.QuickTagName.Should().Be("Робота");
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
            await Task.Delay(10);
        condition().Should().BeTrue();
    }
}

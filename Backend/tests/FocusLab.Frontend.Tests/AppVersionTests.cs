using FluentAssertions;
using FocusLab.Application.Abstractions;
using FocusLab.Application.Focus;
using Frontend.Services;
using Frontend.ViewModels;
using NSubstitute;
using Xunit;

namespace FocusLab.Frontend.Tests;

/// <summary>#133: версія задається один раз у frontend.csproj і береться зі збірки.</summary>
public sealed class AppVersionTests
{
    [Fact]
    public void Current_version_is_a_plain_semantic_version_from_the_assembly()
    {
        AppVersion.Current.Should().MatchRegex(@"^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$");
        AppVersion.Current.Should().NotContain("+", "хеш коміту в «Налаштуваннях» не показуємо");
        AppVersion.Current.Should().Be(AppVersion.FromAssembly(typeof(AppVersion).Assembly));
    }

    [Fact]
    public void Version_is_no_longer_the_hardcoded_placeholder()
        => AppVersion.Current.Should().NotBe("0.0.1");

    [Theory]
    [InlineData(true, "Version v")]
    [InlineData(false, "Версія v")]
    public void Settings_page_shows_the_assembly_version_in_the_current_language(bool english, string prefix)
    {
        var localizer = english ? TestLocalizers.English : TestLocalizers.Ukrainian;
        var store = new TaskBoardStore(Substitute.For<ITaskService>(), Substitute.For<IDialogService>(),
            new FakeClock(new DateTime(2026, 12, 9, 12, 0, 0)), new TaskAttachmentStore(), localizer);
        var provider = Substitute.For<IFocusSettingsProvider>();
        provider.Current.Returns(new FocusSettings());
        var timer = new TimerViewModel(Substitute.For<IFocusTimerService>(), provider, store);
        var settings = new SettingsViewModel(timer, Substitute.For<IAuthService>(), Substitute.For<IFilePickerService>(),
            Substitute.For<IProcessLauncher>(), localizer, Substitute.For<IDialogService>());

        settings.VersionText.Should().Be(prefix + AppVersion.Current);
        timer.Dispose();
    }
}

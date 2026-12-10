using System.ComponentModel;
using System.IO;
using FluentAssertions;
using FocusLab.Application.Abstractions;
using FocusLab.Application.Focus;
using Frontend.Services;
using Frontend.ViewModels;
using NSubstitute;
using Xunit;

namespace FocusLab.Frontend.Tests;

/// <summary>
/// #129: сторінка «Налаштування» показує збережені тривалості таймера (settings.json),
/// а акцентний колір переживає перезапуск (ui-preferences.json).
/// </summary>
public sealed class SettingsPersistenceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "focuslab-settings-" + Guid.NewGuid().ToString("N"));
    private readonly IFocusSettingsProvider _provider = Substitute.For<IFocusSettingsProvider>();
    private readonly IDialogService _dialogs = Substitute.For<IDialogService>();
    private readonly TaskBoardStore _store;

    public SettingsPersistenceTests()
    {
        Directory.CreateDirectory(_dir);
        _store = new TaskBoardStore(
            Substitute.For<ITaskService>(),
            _dialogs,
            new FakeClock(new DateTime(2026, 12, 9, 12, 0, 0)),
            new TaskAttachmentStore(Path.Combine(_dir, "attachments.json")),
            TestLocalizers.Ukrainian);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    private TimerViewModel CreateTimer(FocusSettings saved)
    {
        _provider.Current.Returns(saved);
        return new TimerViewModel(Substitute.For<IFocusTimerService>(), _provider, _store);
    }

    private UiPreferences CreatePreferences()
    {
        var preferences = new UiPreferences { Dialogs = _dialogs };
        preferences.Initialize(_dir);
        return preferences;
    }

    private SettingsViewModel CreateSettings(TimerViewModel timer, UiPreferences? preferences = null)
        => new(timer, Substitute.For<IAuthService>(), Substitute.For<IFilePickerService>(),
            Substitute.For<IProcessLauncher>(), TestLocalizers.Ukrainian, _dialogs,
            preferences: preferences ?? CreatePreferences());

    private string PreferencesFile => Path.Combine(_dir, "ui-preferences.json");

    // ───── тривалості таймера ─────

    [Fact]
    public void Timer_defaults_come_from_the_saved_settings_not_from_hardcoded_values()
    {
        var timer = CreateTimer(new FocusSettings { FocusMinutes = 50, ShortBreakMinutes = 10, SessionsBeforeLongBreak = 6 });

        var settings = CreateSettings(timer);

        settings.WorkDefault.Should().Be(50);
        settings.BreakDefault.Should().Be(10);
        settings.SessionsDefault.Should().Be(6);
    }

    [Fact]
    public void Cycling_a_default_changes_the_timer_and_is_saved_to_settings_json()
    {
        var timer = CreateTimer(new FocusSettings { FocusMinutes = 25 });
        var settings = CreateSettings(timer);

        settings.CycleWorkCommand.Execute(null);

        settings.WorkDefault.Should().Be(45);
        timer.WorkMinutes.Should().Be(45);

        // Збереження відкладене на 400 мс; Dispose записує незбережену зміну одразу.
        timer.Dispose();
        _provider.Received().Save(Arg.Is<FocusSettings>(s => s.FocusMinutes == 45));
    }

    [Fact]
    public void Changing_the_timer_page_updates_the_settings_page()
    {
        var timer = CreateTimer(new FocusSettings());
        var settings = CreateSettings(timer);
        var changed = new List<string?>();
        ((INotifyPropertyChanged)settings).PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        timer.ShortBreakMinutes = 15;

        settings.BreakDefault.Should().Be(15);
        changed.Should().Contain([nameof(SettingsViewModel.BreakDefault), nameof(SettingsViewModel.BreakDefaultText)]);
    }

    [Fact]
    public void A_value_outside_the_steps_cycles_to_the_next_larger_step()
    {
        var timer = CreateTimer(new FocusSettings { FocusMinutes = 30 });
        var settings = CreateSettings(timer);

        settings.CycleWorkCommand.Execute(null);

        settings.WorkDefault.Should().Be(45);
    }

    // ───── акцентний колір ─────

    [Fact]
    public void Without_a_saved_accent_the_first_option_is_selected()
    {
        var settings = CreateSettings(CreateTimer(new FocusSettings()));

        settings.Accents.Single(a => a.IsSelected).Hex.Should().Be("#3B6EF5");
    }

    [Fact]
    public void Selected_accent_survives_a_restart()
    {
        var settings = CreateSettings(CreateTimer(new FocusSettings()));
        var green = settings.Accents.Single(a => a.Hex == "#34B27B");

        settings.SelectAccentCommand.Execute(green);

        File.ReadAllText(PreferencesFile).Should().Contain("#34B27B");

        // «Перезапуск»: новий UiPreferences читає той самий файл, нова сторінка позначає збережений колір.
        var restarted = CreatePreferences();
        restarted.AccentColor.Should().Be("#34B27B");
        var settingsAfterRestart = CreateSettings(CreateTimer(new FocusSettings()), restarted);
        settingsAfterRestart.Accents.Single(a => a.IsSelected).Hex.Should().Be("#34B27B");
    }

    [Fact]
    public void Old_preferences_file_without_accent_still_loads_theme_and_language()
    {
        File.WriteAllText(PreferencesFile, """{ "IsLightTheme": true, "Language": "Українська" }""");

        var preferences = CreatePreferences();

        preferences.IsLightTheme.Should().BeTrue();
        preferences.AccentColor.Should().BeNull();
        _dialogs.DidNotReceiveWithAnyArgs().ShowWarning(default!, default!);
    }

    [Fact]
    public void Invalid_accent_in_the_file_is_ignored()
    {
        File.WriteAllText(PreferencesFile, """{ "IsLightTheme": false, "Language": "Українська", "Accent": "red" }""");

        CreatePreferences().AccentColor.Should().BeNull();
    }

    [Fact]
    public void SetAccent_rejects_a_value_that_is_not_a_hex_color()
    {
        var preferences = CreatePreferences();

        var act = () => preferences.SetAccent("javascript:alert(1)");

        act.Should().Throw<ArgumentException>();
        preferences.AccentColor.Should().BeNull();
    }

    // ───── перемикачі сповіщень (#130) ─────

    [Fact]
    public void Notification_toggles_show_the_saved_values()
    {
        var settings = CreateSettings(CreateTimer(new FocusSettings { PlaySounds = false, NotifyBreaks = false }));

        settings.Sounds.Should().BeFalse();
        settings.NotifyBreaks.Should().BeFalse();
    }

    [Fact]
    public void Turning_toggles_off_saves_them_to_settings_json()
    {
        var timer = CreateTimer(new FocusSettings());
        var settings = CreateSettings(timer);

        settings.Sounds = false;
        settings.NotifyBreaks = false;
        timer.Dispose(); // записує відкладене збереження одразу

        _provider.Received().Save(Arg.Is<FocusSettings>(s => !s.PlaySounds && !s.NotifyBreaks));
    }
}

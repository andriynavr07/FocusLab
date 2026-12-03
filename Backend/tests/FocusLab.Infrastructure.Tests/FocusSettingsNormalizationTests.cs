using FluentAssertions;
using FocusLab.Application.Focus;
using FocusLab.Infrastructure.SystemServices;

namespace FocusLab.Infrastructure.Tests;

/// <summary>Значення таймера поза діапазоном нормалізуються і при збереженні, і при читанні файлу (#120).</summary>
public sealed class FocusSettingsNormalizationTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), $"focuslab-settings-{Guid.NewGuid():N}");

    public FocusSettingsNormalizationTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private string SettingsPath => Path.Combine(_directory, "settings.json");

    public static TheoryData<FocusSettings, FocusSettings> OutOfRange() => new()
    {
        // Нижня межа: 0 і від'ємні значення.
        {
            new FocusSettings { FocusMinutes = 0, ShortBreakMinutes = -5, LongBreakMinutes = 0, SessionsBeforeLongBreak = 0 },
            new FocusSettings { FocusMinutes = 1, ShortBreakMinutes = 1, LongBreakMinutes = 1, SessionsBeforeLongBreak = 2 }
        },
        // Верхня межа.
        {
            new FocusSettings { FocusMinutes = 1000, ShortBreakMinutes = 61, LongBreakMinutes = 500, SessionsBeforeLongBreak = 99 },
            new FocusSettings { FocusMinutes = 180, ShortBreakMinutes = 60, LongBreakMinutes = 120, SessionsBeforeLongBreak = 10 }
        },
        // int.MinValue / int.MaxValue не ламають Math.Clamp.
        {
            new FocusSettings { FocusMinutes = int.MinValue, ShortBreakMinutes = int.MaxValue, LongBreakMinutes = int.MinValue, SessionsBeforeLongBreak = int.MaxValue },
            new FocusSettings { FocusMinutes = 1, ShortBreakMinutes = 60, LongBreakMinutes = 1, SessionsBeforeLongBreak = 10 }
        },
    };

    [Theory]
    [MemberData(nameof(OutOfRange))]
    public void Save_ClampsEveryField(FocusSettings input, FocusSettings expected)
    {
        var provider = new JsonFocusSettingsProvider(SettingsPath);

        provider.Save(input);

        provider.Current.Should().Be(expected);
        new JsonFocusSettingsProvider(SettingsPath).Current.Should().Be(expected, "у файл пишеться вже нормалізоване значення");
    }

    [Fact]
    public void Load_ClampsValuesEditedByHandInFile()
    {
        File.WriteAllText(SettingsPath,
            """{ "focus": { "FocusMinutes": 0, "ShortBreakMinutes": 500, "LongBreakMinutes": -1, "SessionsBeforeLongBreak": 1 } }""");

        var current = new JsonFocusSettingsProvider(SettingsPath).Current;

        current.Should().Be(new FocusSettings { FocusMinutes = 1, ShortBreakMinutes = 60, LongBreakMinutes = 1, SessionsBeforeLongBreak = 2 });
    }

    [Fact]
    public void Save_ValuesInRange_AreKept()
    {
        var settings = new FocusSettings { FocusMinutes = 180, ShortBreakMinutes = 1, LongBreakMinutes = 120, SessionsBeforeLongBreak = 2 };
        var provider = new JsonFocusSettingsProvider(SettingsPath);

        provider.Save(settings);

        provider.Current.Should().Be(settings);
    }
}

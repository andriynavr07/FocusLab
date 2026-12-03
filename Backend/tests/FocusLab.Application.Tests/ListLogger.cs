using Microsoft.Extensions.Logging;

namespace FocusLab.Application.Tests;

/// <summary>Збирає відформатовані повідомлення логу, щоб перевіряти їх у тестах.</summary>
public sealed class ListLogger<T> : ILogger<T>
{
    public List<string> Messages { get; } = new();

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
        Exception? exception, Func<TState, Exception?, string> formatter)
        => Messages.Add(formatter(state, exception));
}

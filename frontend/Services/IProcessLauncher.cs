using System.Diagnostics;
using System.IO;

namespace Frontend.Services;

/// <summary>
/// Відкриває файл, папку чи посилання програмою за замовчуванням.
/// Через інтерфейс ViewModel-і не запускають процеси напряму, і це можна перевірити тестом.
/// </summary>
public interface IProcessLauncher
{
    /// <summary>
    /// Відкриває <paramref name="target"/> (шлях або URL). Кидає виняток, якщо відкрити не вдалося:
    /// <see cref="FileNotFoundException"/> (файлу чи папки вже немає) або
    /// <see cref="System.ComponentModel.Win32Exception"/> (немає програми для відкриття, немає доступу).
    /// </summary>
    void Open(string target);
}

/// <summary>Реалізація через оболонку Windows (<c>UseShellExecute</c>).</summary>
public sealed class ShellProcessLauncher : IProcessLauncher
{
    public void Open(string target)
    {
        // Файл могли видалити чи перемістити після додавання вкладення: кажемо про це зрозуміло,
        // а не віддаємо користувачу «системну помилку» оболонки.
        if (!IsWebAddress(target) && !File.Exists(target) && !Directory.Exists(target))
            throw new FileNotFoundException("Файл або папку не знайдено.", target);

        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
    }

    private static bool IsWebAddress(string target)
        => Uri.TryCreate(target, UriKind.Absolute, out var uri)
           && uri.Scheme is "http" or "https" or "mailto";
}

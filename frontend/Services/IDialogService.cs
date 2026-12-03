using System.Windows;

namespace Frontend.Services;

/// <summary>Діалоги підтвердження та помилок. Через інтерфейс сховища не залежать від MessageBox.</summary>
public interface IDialogService
{
    /// <summary>Запитує підтвердження («Так» / «Ні») і повертає true, якщо користувач погодився.</summary>
    bool Confirm(string message, string title);

    void ShowError(string title, Exception ex);
}

public sealed class WpfDialogService : IDialogService
{
    public bool Confirm(string message, string title)
        => MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;

    public void ShowError(string title, Exception ex)
        => MessageBox.Show($"{Translate(title)}:\n{Translate(UserMessage(ex))}", "FocusLab",
            MessageBoxButton.OK, MessageBoxImage.Error);

    private static string Translate(string text) => UiPreferences.Instance.Translate(text);

    /// <summary>
    /// ArgumentException дописує до Message « (Parameter 'x')» — прибираємо, щоб користувач бачив
    /// лише текст помилки валідації і щоб його можна було знайти в словнику перекладів.
    /// </summary>
    public static string UserMessage(Exception ex)
    {
        ArgumentNullException.ThrowIfNull(ex);
        if (ex is ArgumentException { ParamName: { } param })
        {
            var suffix = $" (Parameter '{param}')";
            if (ex.Message.EndsWith(suffix, StringComparison.Ordinal))
                return ex.Message[..^suffix.Length];
        }

        return ex.Message;
    }
}

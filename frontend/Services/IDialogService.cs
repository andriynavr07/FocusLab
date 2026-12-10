using System.Windows;

namespace Frontend.Services;

/// <summary>Відповідь на питання з трьома варіантами («Так» / «Ні» / «Скасувати»).</summary>
public enum DialogChoice { Yes, No, Cancel }

/// <summary>Діалоги підтвердження та помилок. Через інтерфейс сховища не залежать від MessageBox.</summary>
public interface IDialogService
{
    /// <summary>Запитує підтвердження («Так» / «Ні») і повертає true, якщо користувач погодився.</summary>
    bool Confirm(string message, string title);

    /// <summary>Питання з трьома варіантами. Тексти вже мають бути мовою інтерфейсу.</summary>
    DialogChoice AskYesNoCancel(string message, string title);

    /// <summary>
    /// Показує помилку: заголовок + зрозуміле повідомлення про <paramref name="ex"/> без технічних деталей
    /// (див. <see cref="UserErrorMessages"/>). Деталі виняток має записати в лог викликач.
    /// </summary>
    void ShowError(string title, Exception ex);

    /// <summary>Попередження. <paramref name="message"/> і <paramref name="title"/> уже мають бути мовою інтерфейсу.</summary>
    void ShowWarning(string message, string title);

    /// <summary>Інформаційне повідомлення. Тексти вже мають бути мовою інтерфейсу.</summary>
    void ShowInfo(string message, string title);
}

public sealed class WpfDialogService : IDialogService
{
    public bool Confirm(string message, string title)
        => MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;

    public DialogChoice AskYesNoCancel(string message, string title)
        => MessageBox.Show(message, title, MessageBoxButton.YesNoCancel, MessageBoxImage.Warning) switch
        {
            MessageBoxResult.Yes => DialogChoice.Yes,
            MessageBoxResult.No => DialogChoice.No,
            _ => DialogChoice.Cancel
        };

    public void ShowError(string title, Exception ex)
        => MessageBox.Show($"{Translate(title)}:\n{UserErrorMessages.Describe(ex, UiPreferences.Instance)}", "FocusLab",
            MessageBoxButton.OK, MessageBoxImage.Error);

    public void ShowWarning(string message, string title)
        => MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Warning);

    public void ShowInfo(string message, string title)
        => MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Information);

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

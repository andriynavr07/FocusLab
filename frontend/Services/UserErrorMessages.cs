using System.ComponentModel;
using System.Data.Common;
using System.IO;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Frontend.Services;

/// <summary>
/// Перетворює виняток на зрозуміле користувачу повідомлення без <c>ex.Message</c>, стеку й технічних деталей
/// (текст SQLite, шляхи, імена типів). Подробиці завжди йдуть у лог, а не на екран.
/// </summary>
public static class UserErrorMessages
{
    public const string Database =
        "База даних недоступна або заблокована. Закрийте інші програми, що її використовують, і повторіть спробу.";

    public const string FileNotFound = "Файл або папку не знайдено. Можливо, їх переміщено або видалено.";

    public const string AccessDenied = "Немає доступу до файлу або папки. Перевірте права доступу.";

    public const string FileIo =
        "Не вдалося прочитати або записати файл. Перевірте вільне місце на диску й чи не використовує його інша програма.";

    public const string CorruptFile = "Файл пошкоджено або він має неправильний формат.";

    public const string NoApplication = "У системі немає програми для відкриття цього файлу.";

    public const string RecordNotFound = "Запис не знайдено. Можливо, його вже видалено.";

    /// <summary>Невідома помилка: ті самі слова, що й у глобальному обробнику.</summary>
    public const string Unexpected = GlobalExceptionHandler.RecoverableMessage;

    // Коди Win32/ShellExecute, які повертає Process.Start з UseShellExecute = true.
    private const int ErrorFileNotFound = 2;
    private const int ErrorPathNotFound = 3;
    private const int ErrorAccessDenied = 5;
    private const int ErrorNoAssociation = 1155;
    private const int ShellNoAssociation = 31;

    /// <summary>Український текст-оригінал (ключ словника перекладів). Його зручно зберігати у властивості й перекладати в getter.</summary>
    public static string DescribeSource(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        // Перший відомий тип у ланцюжку (від зовнішнього до внутрішнього): виняток-обгортка не маскує причину.
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (Classify(current) is { } message)
                return message;
        }

        return Unexpected;
    }

    /// <summary>Те саме, але вже мовою інтерфейсу.</summary>
    public static string Describe(Exception exception, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        return localizer.Translate(DescribeSource(exception));
    }

    private static string? Classify(Exception exception) => exception switch
    {
        // Помилки валідації сервісів (ArgumentException з українським текстом) — це і є повідомлення для користувача.
        // Службові ArgumentNull/OutOfRange — помилки програмування, їх текст користувачу не показуємо.
        ArgumentException when exception.GetType() == typeof(ArgumentException) => WpfDialogService.UserMessage(exception),
        KeyNotFoundException => RecordNotFound,
        DbException or DbUpdateException => Database,
        FileNotFoundException or DirectoryNotFoundException or DriveNotFoundException => FileNotFound,
        UnauthorizedAccessException => AccessDenied,
        Win32Exception win32 => ClassifyWin32(win32.NativeErrorCode),
        JsonException => CorruptFile,
        IOException => FileIo,
        _ => null
    };

    private static string? ClassifyWin32(int nativeErrorCode) => nativeErrorCode switch
    {
        ErrorNoAssociation or ShellNoAssociation => NoApplication,
        ErrorFileNotFound or ErrorPathNotFound => FileNotFound,
        ErrorAccessDenied => AccessDenied,
        _ => null
    };
}

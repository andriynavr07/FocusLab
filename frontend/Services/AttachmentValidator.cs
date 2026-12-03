using System.IO;
using FocusLab.Application.Validation;

namespace Frontend.Services;

/// <summary>
/// Перевірка вкладень перед збереженням і перед відкриттям. Повертає текст помилки
/// (ключ для локалізації) або null. Існування файлу/папки перевіряється окремо,
/// бо вкладення зі сховища можуть посилатися на вже видалені файли.
/// </summary>
public static class AttachmentValidator
{
    /// <summary>Формат і довжина: посилання — лише http/https, шляхи — межі довжини.</summary>
    public static string? Validate(AttachmentKind kind, string? target, string? name = null)
    {
        var error = kind == AttachmentKind.Link
            ? InputValidation.ValidateWebLink(target)
            : InputValidation.ValidateAttachmentPath(target);
        if (error is not null)
            return error;

        if (name is { Length: > InputLimits.MaxAttachmentNameLength })
            return $"Назва вкладення не може бути довшою за {InputLimits.MaxAttachmentNameLength} символів.";

        return null;
    }

    /// <summary>Те саме, що <see cref="Validate"/>, плюс файл або папка мають існувати.</summary>
    public static string? ValidateNew(AttachmentKind kind, string? target)
    {
        if (Validate(kind, target) is { } error)
            return error;

        return kind switch
        {
            AttachmentKind.File when !File.Exists(target) => "Файл не знайдено.",
            AttachmentKind.Folder when !Directory.Exists(target) => "Папку не знайдено.",
            _ => null
        };
    }
}

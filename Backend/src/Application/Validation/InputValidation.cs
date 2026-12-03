namespace FocusLab.Application.Validation;

/// <summary>
/// Перевірки вводу без залежностей від UI чи БД. Методи повертають текст помилки
/// (українською — ключ для локалізації в UiPreferences) або null, якщо все гаразд.
/// </summary>
public static class InputValidation
{
    /// <summary>
    /// Складність пароля: літера й цифра, не довше <see cref="InputLimits.MaxPasswordLength"/>.
    /// Мінімальну довжину перевіряє AuthService окремо (там своє повідомлення).
    /// </summary>
    public static string? ValidatePasswordStrength(string? password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < InputLimits.MinPasswordLength)
            return null;

        if (password.Length > InputLimits.MaxPasswordLength)
            return $"Пароль не може бути довшим за {InputLimits.MaxPasswordLength} символів.";

        if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit))
            return "Пароль має містити хоча б одну літеру й одну цифру.";

        return null;
    }

    /// <summary>
    /// Посилання-вкладення: лише абсолютні http/https URL з хостом. Відкидає file:, javascript:,
    /// data:, mailto:, відносні шляхи тощо — їх небезпечно передавати в Process.Start.
    /// </summary>
    public static string? ValidateWebLink(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return "Вкажіть адресу посилання.";

        var trimmed = url.Trim();
        if (trimmed.Length > InputLimits.MaxUrlLength)
            return $"Посилання не може бути довшим за {InputLimits.MaxUrlLength} символів.";

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrEmpty(uri.Host))
            return "Дозволені лише посилання http:// або https://.";

        return null;
    }

    /// <summary>Шлях до файлу чи папки: довжина шляху та імені, без недопустимих символів.</summary>
    public static string? ValidateAttachmentPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return "Шлях до вкладення порожній.";

        if (path.Length > InputLimits.MaxAttachmentPathLength)
            return $"Шлях до вкладення не може бути довшим за {InputLimits.MaxAttachmentPathLength} символів.";

        if (path.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            return "Шлях до вкладення містить недопустимі символи.";

        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        if (name.Length > InputLimits.MaxAttachmentNameLength)
            return $"Назва вкладення не може бути довшою за {InputLimits.MaxAttachmentNameLength} символів.";

        return null;
    }
}

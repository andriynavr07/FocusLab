namespace FocusLab.Application.Logging;

/// <summary>Приховує чутливі дані перед записом у лог.</summary>
public static class LogSanitizer
{
    /// <summary>"oleh@example.com" → "o***@example.com". Домен лишаємо для діагностики.</summary>
    public static string MaskEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return "(порожньо)";

        var at = email.IndexOf('@');
        return at <= 0 ? "***" : $"{email[0]}***{email[at..]}";
    }
}

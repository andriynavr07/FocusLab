namespace FocusLab.Application.Validation;

/// <summary>
/// Межі для всього, що вводить користувач. Одне місце, щоб UI (MaxLength, лічильники)
/// і сервіси перевіряли однаково. Таблиця точок вводу — documents/input-validation.md.
/// </summary>
public static class InputLimits
{
    public const int MaxTaskTitleLength = 255;
    public const int MaxTaskDescriptionLength = 4000;
    public const int MaxSubtaskTitleLength = 255;
    public const int MaxSubtasksPerTask = 50;
    public const int MaxTagsPerTask = 10;

    public const int MaxNameLength = 100;
    /// <summary>RFC 5321: адреса не довша за 254 символи.</summary>
    public const int MaxEmailLength = 254;
    public const int MinPasswordLength = 8;
    /// <summary>Верхня межа, щоб PBKDF2 не хешував мегабайтні рядки.</summary>
    public const int MaxPasswordLength = 128;

    public const int MaxAttachmentNameLength = 255;
    public const int MaxAttachmentPathLength = 1024;
    public const int MaxUrlLength = 2048;
}

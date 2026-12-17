using System.IO;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Frontend.Services;

public enum AttachmentKind
{
    File,
    Folder,
    Link
}

public sealed class TaskAttachment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int TaskId { get; set; }
    public AttachmentKind Kind { get; set; }
    public string Name { get; set; } = string.Empty;
    /// <summary>Шлях до файлу/папки або URL.</summary>
    public string Target { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public DateTime AddedAt { get; set; } = DateTime.Now;
}

/// <summary>
/// Локальне сховище вкладень задач (файли, папки, посилання) у JSON-файлі, шлях до якого
/// передається через конструктор (у застосунку — %AppData%\FocusLab\attachments.json).
/// Якщо шлях не заданий, вкладення живуть лише в пам'яті (зручно для тестів).
/// У БД поки немає таблиці вкладень, тому дані зберігаються на боці клієнта.
/// Коли бекенд додасть сутність Attachment, достатньо замінити реалізацію цього класу.
/// </summary>
public sealed class TaskAttachmentStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly string? _file;
    private List<TaskAttachment>? _items;

    private readonly ILogger<TaskAttachmentStore> _logger;

    public TaskAttachmentStore(string? filePath = null, ILogger<TaskAttachmentStore>? logger = null)
    {
        _file = filePath;
        _logger = logger ?? NullLogger<TaskAttachmentStore>.Instance;
    }

    /// <summary>Спрацьовує після зміни списку вкладень задачі; параметр — Id задачі (#135).</summary>
    public event Action<int>? Changed;

    public IReadOnlyList<TaskAttachment> GetFor(int taskId)
        => Items().Where(a => a.TaskId == taskId).OrderBy(a => a.AddedAt).ToList();

    public void Add(TaskAttachment attachment)
    {
        ArgumentNullException.ThrowIfNull(attachment);
        if (AttachmentValidator.Validate(attachment.Kind, attachment.Target, attachment.Name) is { } error)
            throw new ArgumentException(error, nameof(attachment));

        Items().Add(attachment);
        Save();
        Changed?.Invoke(attachment.TaskId);
    }

    public void Remove(Guid id)
    {
        var taskId = Items().FirstOrDefault(a => a.Id == id)?.TaskId;
        if (Items().RemoveAll(a => a.Id == id) > 0)
        {
            Save();
            if (taskId is { } owner)
                Changed?.Invoke(owner);
        }
    }

    public void RemoveForTask(int taskId)
    {
        if (Items().RemoveAll(a => a.TaskId == taskId) > 0)
        {
            Save();
            Changed?.Invoke(taskId);
        }
    }

    private List<TaskAttachment> Items()
    {
        if (_items is not null)
            return _items;

        try
        {
            _items = _file is not null && File.Exists(_file)
                ? JsonSerializer.Deserialize<List<TaskAttachment>>(File.ReadAllText(_file)) ?? []
                : [];
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не вдалося прочитати файл вкладень, починаємо з порожнього списку");
            _items = [];
        }

        return _items;
    }

    private void Save()
    {
        if (_file is null)
            return;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file, JsonSerializer.Serialize(_items, Json));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не вдалося зберегти файл вкладень");
        }
    }
}

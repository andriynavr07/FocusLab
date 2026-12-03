using System.Text.Json;
using FocusLab.Application.Abstractions;
using FocusLab.Application.Dto;
using FocusLab.Domain.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using TaskStatus = FocusLab.Domain.Enums.TaskStatus;

namespace FocusLab.Application.Services;

public class TaskService : ITaskService
{
    public const int MaxTitleLength = 255;
    public const int MaxProjectLength = 100;

    private readonly ITaskRepository _repository;
    private readonly IClock _clock;
    private readonly ILogger<TaskService> _logger;

    public TaskService(ITaskRepository repository, IClock clock, ILogger<TaskService>? logger = null)
    {
        _repository = repository;
        _clock = clock;
        _logger = logger ?? NullLogger<TaskService>.Instance;
    }

    public async Task<IReadOnlyList<TaskDto>> GetAllAsync(CancellationToken ct = default)
    {
        var items = await _repository.GetAllAsync(ct);
        return items.Select(ToDto).ToList();
    }

    public async Task<TaskDto> CreateAsync(TaskDto task, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(task);
        ValidateContent(task);

        var entity = new TaskItem
        {
            AccountId = task.AccountId,
            Title = ValidateTitle(task.Title),
            Description = task.Description,
            Project = NormalizeProject(task.Project),
            Deadline = task.Deadline,
            EstimatedMinutes = NormalizeEstimate(task.EstimatedMinutes),
            Priority = task.Priority,
            Status = TaskStatus.Todo,          // нова задача завжди починає з Todo
            CreatedAt = _clock.UtcNow,         // час береться з IClock, а не з DateTime.UtcNow
            TaskTags = task.TagIds.Distinct().Select(tagId => new TaskTag { TagId = tagId }).ToList(),
            ChecklistJson = SerializeSubtasks(task.Subtasks)
        };

        await _repository.AddAsync(entity, ct);

        // Id з'являється лише після AddAsync, тому логуємо тут. Назву й опис не пишемо.
        _logger.LogInformation("Задачу {TaskId} створено (пріоритет {Priority})", entity.Id, entity.Priority);
        return ToDto(entity);
    }

    public async Task<TaskDto> UpdateAsync(TaskDto task, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(task);
        ValidateContent(task);

        var entity = await _repository.GetByIdAsync(task.Id, ct)
            ?? throw new KeyNotFoundException($"Задачу з Id={task.Id} не знайдено.");

        entity.Title = ValidateTitle(task.Title);
        entity.Description = task.Description;
        entity.Project = NormalizeProject(task.Project);
        entity.Deadline = task.Deadline;
        entity.EstimatedMinutes = NormalizeEstimate(task.EstimatedMinutes);
        entity.ChecklistJson = SerializeSubtasks(task.Subtasks);
        entity.Priority = task.Priority;

        if (task.Status != entity.Status)
        {
            entity.Status = task.Status;
            entity.CompletedAt = task.Status == TaskStatus.Done ? _clock.UtcNow : null;
        }

        await _repository.UpdateAsync(entity, ct);
        await _repository.SetTagsAsync(entity.Id, task.TagIds, ct);
        entity.TaskTags = task.TagIds.Distinct()
            .Select(tagId => new TaskTag { TaskId = entity.Id, TagId = tagId })
            .ToList();

        _logger.LogInformation("Задачу {TaskId} оновлено (статус {Status})", entity.Id, entity.Status);
        return ToDto(entity);
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        await _repository.DeleteAsync(id, ct);
        _logger.LogInformation("Задачу {TaskId} видалено", id);
    }

    private static string ValidateTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("Назва задачі не може бути порожньою.", nameof(title));

        var trimmed = title.Trim();
        if (trimmed.Length > MaxTitleLength)
            throw new ArgumentException($"Назва задачі не може бути довшою за {MaxTitleLength} символів.", nameof(title));

        return trimmed;
    }

    private static int? NormalizeEstimate(int? minutes)
        => minutes is > 0 ? minutes : null;

    private static string? NormalizeProject(string? project)
    {
        if (string.IsNullOrWhiteSpace(project)) return null;
        var trimmed = project.Trim();
        return trimmed.Length <= MaxProjectLength
            ? trimmed
            : throw new ArgumentException($"Назва проєкту не може бути довшою за {MaxProjectLength} символів.", nameof(project));
    }

    /// <summary>Опис, підзадачі й теги: межі з <see cref="Validation.InputLimits"/>. Назву перевіряє ValidateTitle.</summary>
    private static void ValidateContent(TaskDto task)
    {
        if (task.Description?.Length > Validation.InputLimits.MaxTaskDescriptionLength)
            throw new ArgumentException(
                $"Опис задачі не може бути довшим за {Validation.InputLimits.MaxTaskDescriptionLength} символів.", nameof(task));

        var subtasks = task.Subtasks;
        if (subtasks.Count > Validation.InputLimits.MaxSubtasksPerTask)
            throw new ArgumentException(
                $"У задачі може бути не більше {Validation.InputLimits.MaxSubtasksPerTask} підзадач.", nameof(task));

        foreach (var subtask in subtasks)
        {
            if (subtask.Title?.Trim().Length > Validation.InputLimits.MaxSubtaskTitleLength)
                throw new ArgumentException(
                    $"Назва підзадачі не може бути довшою за {Validation.InputLimits.MaxSubtaskTitleLength} символів.", nameof(task));
        }

        if (task.TagIds.Distinct().Count() > Validation.InputLimits.MaxTagsPerTask)
            throw new ArgumentException(
                $"До задачі можна додати не більше {Validation.InputLimits.MaxTagsPerTask} тегів.", nameof(task));
    }

    private static TaskDto ToDto(TaskItem t) => new()
    {
        Id = t.Id,
        AccountId = t.AccountId,
        Title = t.Title,
        Description = t.Description,
        Project = t.Project,
        Deadline = t.Deadline,
        EstimatedMinutes = t.EstimatedMinutes,
        Priority = t.Priority,
        Status = t.Status,
        CreatedAt = t.CreatedAt,
        CompletedAt = t.CompletedAt,
        TagIds = t.TaskTags.Select(taskTag => taskTag.TagId).ToList(),
        Subtasks = DeserializeSubtasks(t.ChecklistJson)
    };

    private static string SerializeSubtasks(IEnumerable<TaskSubtaskDto> subtasks)
        => JsonSerializer.Serialize(subtasks);

    private static List<TaskSubtaskDto> DeserializeSubtasks(string json)
        => JsonSerializer.Deserialize<List<TaskSubtaskDto>>(json)
            ?? throw new InvalidOperationException("Не вдалося прочитати чек-лист задачі.");
}

using System.Collections.ObjectModel;
using System.ComponentModel;
using FocusLab.Application.Abstractions;
using FocusLab.Application.Dto;
using FocusLab.Domain.Enums;
using Frontend.ViewModels;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using TaskStatus = FocusLab.Domain.Enums.TaskStatus;

namespace Frontend.Services;

/// <summary>
/// Спільна для всіх сторінок колекція задач. Будь-яка зміна рядка (статус, назва, дедлайн…)
/// автоматично зберігається в БД через ITaskService. Операції з БД виконуються строго
/// послідовно (SemaphoreSlim), тому Create завжди завершиться до Update/Delete того ж рядка.
/// </summary>
public sealed class TaskBoardStore
{
    private static readonly HashSet<string> PersistedProperties =
    [
        nameof(TaskRow.Title), nameof(TaskRow.PriorityKey),
        nameof(TaskRow.Description), nameof(TaskRow.DueDate), nameof(TaskRow.Status),
        nameof(TaskRow.EstimatedMinutes), nameof(TaskRow.TagIds), nameof(TaskRow.Subtasks),
        nameof(TaskRow.Project)
    ];

    private readonly ITaskService _service;
    private readonly IDialogService _dialogs;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _isLoading;
    private readonly ILogger<TaskBoardStore> _logger;

    public TaskBoardStore(
        ITaskService service,
        IDialogService? dialogs = null,
        IAppClock? clock = null,
        TaskAttachmentStore? attachments = null,
        ILocalizer? localizer = null,
        ILogger<TaskBoardStore>? logger = null)
    {
        _service = service;
        _dialogs = dialogs ?? new WpfDialogService();
        Clock = clock ?? AppClock.Instance;
        Localizer = localizer ?? UiPreferences.Instance;
        Attachments = attachments ?? new TaskAttachmentStore();
        _logger = logger ?? NullLogger<TaskBoardStore>.Instance;
        Attachments.Changed += RefreshResourceCount;

        Rows.CollectionChanged += (_, e) =>
        {
            if (e.OldItems is not null)
                foreach (TaskRow row in e.OldItems)
                    row.PropertyChanged -= Row_PropertyChanged;

            if (e.NewItems is not null)
                foreach (TaskRow row in e.NewItems)
                {
                    Prepare(row);
                    row.PropertyChanged += Row_PropertyChanged;
                }

            if (!_isLoading)
                Changed?.Invoke(this, EventArgs.Empty);
        };
    }

    public ObservableCollection<TaskRow> Rows { get; } = new();

    /// <summary>Діалоги, спільні для всіх сторінок: ViewModel-і показують помилки через них, а не через MessageBox.</summary>
    public IDialogService Dialogs => _dialogs;

    public IAppClock Clock { get; }

    /// <summary>Мова інтерфейсу для всіх сторінок, що працюють із цим сховищем.</summary>
    public ILocalizer Localizer { get; }

    /// <summary>Локальні вкладення задач (файли, папки, посилання).</summary>
    public TaskAttachmentStore Attachments { get; }

    public event EventHandler? Changed;

    public async Task LoadAsync()
    {
        _isLoading = true;
        try
        {
            var tasks = await _service.GetAllAsync();
            Rows.Clear();
            foreach (var dto in tasks)
                Rows.Add(FromDto(dto));
        }
        catch (Exception ex)
        {
            ShowError("Не вдалося завантажити задачі", ex);
        }
        finally
        {
            _isLoading = false;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Add(TaskRow row)
    {
        Rows.Add(row);
        Enqueue(async () =>
        {
            var created = await _service.CreateAsync(ToDto(row));
            row.Id = created.Id;

            // CreateAsync завжди ставить Todo; якщо рядок уже має інший статус — дописуємо.
            if (created.Status != ParseStatus(row.Status))
                await _service.UpdateAsync(ToDto(row));
        });
    }

    public bool Remove(TaskRow row)
    {
        var confirmed = _dialogs.Confirm(
            string.Format(Localizer.Translate("Видалити завдання «{0}»?"), row.Title),
            Localizer.Translate("Підтвердження видалення"));
        if (!confirmed)
            return false;

        Rows.Remove(row);
        if (row.Id != 0)
            Attachments.RemoveForTask(row.Id);
        Enqueue(async () =>
        {
            if (row.Id != 0)
                await _service.DeleteAsync(row.Id);
        });
        return true;
    }

    public void Prepare(TaskRow row)
        => row.DeleteCommand = new RelayCommand(_ => Remove(row));

    private void Row_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_isLoading || sender is not TaskRow row)
            return;

        if (e.PropertyName is not null && PersistedProperties.Contains(e.PropertyName))
        {
            Enqueue(async () =>
            {
                // Id читаємо всередині черги: якщо Create ще не завершився, він виконається раніше.
                if (row.Id != 0 && Rows.Contains(row))
                    await _service.UpdateAsync(ToDto(row));
            });
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private async void Enqueue(Func<Task> operation)
    {
        // async void: жоден виняток не має вийти за межі методу, інакше він піде в глобальний
        // обробник як необроблений. Внутрішній catch показує помилку збереження користувачу,
        // зовнішній ловить збої самої черги (і діалогу), щоб не повалити застосунок.
        try
        {
            await _gate.WaitAsync();
            try
            {
                await operation();
            }
            catch (Exception ex)
            {
                ShowError("Не вдалося зберегти зміни", ex);
            }
            finally
            {
                _gate.Release();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Збій черги збереження змін");
        }
    }

    // ───── мапінг UI ↔ DTO ─────

    /// <summary>Лічильник «Ресурси: N» на картці дошки відповідає реальній кількості вкладень (#135).</summary>
    private void RefreshResourceCount(int taskId)
    {
        var row = Rows.FirstOrDefault(r => r.Id == taskId);
        if (row is not null)
            row.ResourceCount = Attachments.GetFor(taskId).Count;
    }

    private TaskRow FromDto(TaskDto dto) => new(Clock, Localizer)
    {
        Id = dto.Id,
        ResourceCount = Attachments.GetFor(dto.Id).Count,
        CreatedAt = dto.CreatedAt,
        TagIds = dto.TagIds.ToArray(),
        Subtasks = dto.Subtasks.ToArray(),
        Title = dto.Title,
        Description = dto.Description ?? string.Empty,
        Project = dto.Project,
        PriorityKey = dto.Priority switch
        {
            Priority.Critical => "Critical",
            Priority.High => "High",
            Priority.Medium => "Medium",
            _ => "Low"
        },
        EstimatedMinutes = dto.EstimatedMinutes,
        Status = dto.Status.ToString(),
        // CompletedAt задаємо після Status: сеттер Status скидає/ставить його сам.
        CompletedAt = dto.CompletedAt?.ToLocalTime(),
        // У БД дата в UTC; в UI — локальний час (з годинами й хвилинами).
        DueDate = (dto.Deadline ?? dto.CreatedAt).ToLocalTime()
    };

    private static TaskDto ToDto(TaskRow row) => new()
    {
        Id = row.Id,
        Title = row.Title,
        Description = string.IsNullOrWhiteSpace(row.Description) ? null : row.Description,
        // Без цього поля UpdateAsync перезаписував би проєкт у БД на null (#128).
        Project = row.Project,
        Priority = row.PriorityKey switch
        {
            "Critical" => Priority.Critical,
            "High" => Priority.High,
            "Medium" => Priority.Medium,
            _ => Priority.Low
        },
        EstimatedMinutes = row.EstimatedMinutes,
        Status = ParseStatus(row.Status),
        Deadline = DateTime.SpecifyKind(row.DueDate, DateTimeKind.Local),
        TagIds = row.TagIds.ToList(),
        Subtasks = row.Subtasks.ToList()
    };

    private static TaskStatus ParseStatus(string status)
        => Enum.TryParse<TaskStatus>(status, out var parsed) ? parsed : TaskStatus.Todo;

    private void ShowError(string title, Exception ex)
    {
        _logger.LogError(ex, "{Title}", title);
        _dialogs.ShowError(title, ex);
    }
}

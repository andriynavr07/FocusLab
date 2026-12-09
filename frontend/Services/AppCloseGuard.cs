using FocusLab.Application.Focus;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Frontend.Services;

/// <summary>
/// Що робити із фокус-сесією, коли користувач закриває головне вікно (SC-06, #131).
/// Логіку винесено з App.xaml.cs, щоб покрити тестами всі три варіанти діалогу.
/// </summary>
public sealed class AppCloseGuard
{
    public const string ActiveSessionQuestion =
        "Фокус-сесія ще триває.\n\nТак — закрити й зберегти її як перервану.\nНі — закрити без збереження незавершеної сесії.\nСкасувати — продовжити роботу.";

    public const string PendingSessionQuestion =
        "Попередню фокус-сесію не вдалося записати.\n\nТак — повторити збереження.\nНі — закрити без збереження цієї сесії.\nСкасувати — продовжити роботу.";

    public const string RetryFailedMessage =
        "Не вдалося зберегти сесію. Вона залишиться в пам'яті, поки застосунок відкритий.";

    public const string InterruptedSaveFailedMessage =
        "Не вдалося записати перервану сесію. Спробуйте закрити ще раз, щоб повторити збереження.";

    public const string StopFailedMessage =
        "Не вдалося завершити фокус-сесію. Застосунок залишився відкритим.";

    private const string Title = "FocusLab";

    private readonly IFocusTimerService _timer;
    private readonly IDialogService _dialogs;
    private readonly ILocalizer _localizer;
    private readonly ILogger _logger;

    public AppCloseGuard(IFocusTimerService timer, IDialogService dialogs, ILocalizer localizer, ILogger? logger = null)
    {
        _timer = timer ?? throw new ArgumentNullException(nameof(timer));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _localizer = localizer ?? throw new ArgumentNullException(nameof(localizer));
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>
    /// Чи треба питати користувача. App перевіряє це синхронно, щоб встигнути скасувати закриття
    /// (e.Cancel) до першого await.
    /// </summary>
    public bool NeedsConfirmation => _timer.HasActiveSession || _timer.PendingUnsavedSessions > 0;

    /// <summary>Показує діалог і, залежно від відповіді, зупиняє/зберігає сесію. true — вікно можна закрити.</summary>
    public async Task<bool> ConfirmCloseAsync()
    {
        if (!NeedsConfirmation)
            return true;

        return _timer.HasActiveSession
            ? await HandleActiveSessionAsync()
            : await HandlePendingSessionsAsync();
    }

    private async Task<bool> HandleActiveSessionAsync()
    {
        var answer = _dialogs.AskYesNoCancel(_localizer.Translate(ActiveSessionQuestion), Title);
        if (answer == DialogChoice.Cancel)
            return false;

        var save = answer == DialogChoice.Yes;
        try
        {
            await _timer.StopAsync(saveInterruptedSession: save);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не вдалося завершити фокус-сесію при закритті");
            _dialogs.ShowWarning(_localizer.Translate(StopFailedMessage), Title);
            return false;
        }

        if (save && _timer.PendingUnsavedSessions > 0)
        {
            // Запис у БД не вдався: сесія лежить у пам'яті, тож не закриваємось, щоб її не втратити.
            _dialogs.ShowWarning(_localizer.Translate(InterruptedSaveFailedMessage), Title);
            return false;
        }

        return true;
    }

    private async Task<bool> HandlePendingSessionsAsync()
    {
        var answer = _dialogs.AskYesNoCancel(_localizer.Translate(PendingSessionQuestion), Title);
        if (answer == DialogChoice.Cancel)
            return false;

        if (answer == DialogChoice.Yes)
        {
            await _timer.RetryPendingAsync();
            if (_timer.PendingUnsavedSessions > 0)
            {
                _dialogs.ShowWarning(_localizer.Translate(RetryFailedMessage), Title);
                return false;
            }
        }

        return true;
    }
}

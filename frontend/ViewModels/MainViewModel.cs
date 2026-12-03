using System.IO;
using System.Windows;
using FocusLab.Application.Abstractions;
using FocusLab.Application.Focus;
using FocusLab.Infrastructure.SystemServices;
using Frontend.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Frontend.ViewModels;

public class MainViewModel : ViewModelBase
{
    private readonly IAuthService _auth;
    private readonly ITaskService _tasks;
    private readonly ICatalogService _catalog;
    private readonly ICurrentAccount _currentAccount;
    private readonly IFocusTimerService _focusTimer;
    private readonly IFocusSettingsProvider _focusSettings;
    private readonly IActivityService _activity;
    private readonly IDialogService _dialogs;
    private readonly IAppClock _clock;
    private readonly IFilePickerService _filePicker;
    private readonly IProcessLauncher _launcher;
    private readonly ILocalizer _localizer;
    private ViewModelBase? _current;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<MainViewModel> _logger;

    public ViewModelBase? Current
    {
        get => _current;
        private set
        {
            _current = value;
            OnPropertyChanged();
        }
    }

    public MainViewModel(
        IAuthService auth,
        ITaskService tasks,
        ICatalogService catalog,
        ICurrentAccount currentAccount,
        IFocusTimerService focusTimer,
        IFocusSettingsProvider focusSettings,
        IActivityService activity,
        IDialogService dialogs,
        IAppClock clock,
        IFilePickerService filePicker,
        IProcessLauncher launcher,
        ILocalizer localizer,
        ILoggerFactory loggerFactory)
    {
        _auth = auth;
        _tasks = tasks;
        _catalog = catalog;
        _currentAccount = currentAccount;
        _focusTimer = focusTimer;
        _focusSettings = focusSettings;
        _activity = activity;
        _dialogs = dialogs;
        _clock = clock;
        _filePicker = filePicker;
        _launcher = launcher;
        _localizer = localizer;
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<MainViewModel>();
    }

    public async void Start()
    {
        try
        {
            if (await _auth.IsRegisteredAsync())
                ShowLogin();
            else
                ShowRegister();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Не вдалося прочитати акаунт");
            MessageBox.Show($"{_localizer.Translate("Не вдалося прочитати акаунт")}:\n{ex.Message}", "FocusLab",
                MessageBoxButton.OK, MessageBoxImage.Error);
            ShowLogin();
        }
    }

    private void ShowRegister()
    {
        var viewModel = new RegisterViewModel(_auth, _localizer);
        viewModel.Registered += ShowWorkspace;
        viewModel.LoginRequested += ShowLogin;
        Current = viewModel;
    }

    private void ShowLogin()
    {
        var viewModel = new LoginViewModel(_auth, ShowWorkspace, _localizer);
        viewModel.RegisterRequested += ShowRegister;
        Current = viewModel;
    }

    private async void ShowWorkspace()
    {
        // async void: виняток не має вийти за межі методу й повалити застосунок.
        try
        {
            await OpenWorkspaceAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Не вдалося відкрити робочу область");
            MessageBox.Show(
                $"{_localizer.Translate("Не вдалося відкрити робочу область")}.\n{_localizer.Translate(GlobalExceptionHandler.RecoverableMessage)}",
                "FocusLab", MessageBoxButton.OK, MessageBoxImage.Error);
            Logout();
        }
    }

    private async Task OpenWorkspaceAsync()
    {
        // Ім'я та пошта, збережені під час реєстрації, потрібні до створення сторінок (Налаштування, аватар).
        await LoadProfileAsync();

        var attachments = new TaskAttachmentStore(
            Path.Combine(AppPaths.Root, "attachments.json"),
            _loggerFactory.CreateLogger<TaskAttachmentStore>());
        var store = new TaskBoardStore(_tasks, _dialogs, _clock, attachments, _localizer,
            _loggerFactory.CreateLogger<TaskBoardStore>());
        var timer = new TimerViewModel(_focusTimer, _focusSettings, store);
        Current = new WorkspaceViewModel(store, timer, _activity, _auth, _catalog, _filePicker, _launcher,
            onLogout: Logout, loggerFactory: _loggerFactory);
        await store.LoadAsync();
    }

    private async Task LoadProfileAsync()
    {
        try
        {
            var profile = await _auth.GetCurrentProfileAsync();
            if (profile is not null)
                UserSession.Instance.SetProfile(profile.Name, profile.Email);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Не вдалося завантажити профіль");
            MessageBox.Show($"{_localizer.Translate("Не вдалося завантажити профіль")}:\n{ex.Message}", "FocusLab",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Logout()
    {
        _currentAccount.SignOut();
        UserSession.Instance.Clear();
        ShowLogin();
    }
}

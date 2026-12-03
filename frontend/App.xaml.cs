using System.ComponentModel;
using System.IO;
using System.Windows;
using FocusLab.Application.Abstractions;
using FocusLab.Application.Focus;
using FocusLab.Application.Services;
using FocusLab.Infrastructure;
using FocusLab.Infrastructure.Logging;
using FocusLab.Infrastructure.Persistence;
using FocusLab.Infrastructure.SystemServices;
using Frontend.Services;
using Frontend.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Frontend;

public partial class App : Application
{
    private IHost? _host;
    private bool _closeConfirmed;
    private readonly GlobalExceptionHandler _errors;

    public App()
    {
        // Обробники реєструємо до OnStartup: помилки старту теж мають потрапити в лог.
        _errors = new GlobalExceptionHandler(
            logger: () => _host?.Services.GetService<ILogger<App>>(),
            presenter: new WpfErrorPresenter(),
            localizer: UiPreferences.Instance,
            shutdown: ShutdownAfterFatalError,
            flushLogs: FlushLogs,
            fallbackLogPath: Path.Combine(AppPaths.LogsDirectory, "startup-errors.log"));

        // 1. Необроблений виняток у UI-потоці: логуємо, показуємо повідомлення і продовжуємо роботу.
        DispatcherUnhandledException += (_, e) => e.Handled = _errors.HandleUiException(e.Exception);

        // 2. Необроблений виняток у будь-якому потоці. Runtime усе одно завершить процес — встигаємо записати лог.
        AppDomain.CurrentDomain.UnhandledException += (_, e) => _errors.HandleDomainException(e.ExceptionObject, e.IsTerminating);

        // 3. Виняток у Task, який ніхто не await-нув.
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            _errors.HandleUnobservedTask(e.Exception);
            e.SetObserved();
        };
    }

    // Критична помилка: закриваємося контрольовано (хост диспозиться в OnExit і дописує лог на диск).
    private void ShutdownAfterFatalError(int exitCode)
        => Dispatcher.BeginInvoke(new Action(() => Shutdown(exitCode)));

    private void FlushLogs()
    {
        _host?.Dispose();
        _host = null;
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Поки йде ініціалізація БД, вікна ще немає — не даємо застосунку закритися.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        try
        {
            AppPaths.EnsureCreated();
            UiPreferences.Instance.Initialize(AppPaths.Root);

            _host = Host.CreateDefaultBuilder()
                .ConfigureLogging(logging =>
                {
                    // Console/Debug/EventLog з CreateDefaultBuilder у WPF ніхто не бачить — пишемо у файл.
                    logging.ClearProviders();
                    logging.AddFileLogging(new FileLoggingOptions(AppPaths.LogsDirectory)
                    {
#if DEBUG
                        MinimumLevel = LogLevel.Debug,
#endif
                    });
                })
                .ConfigureServices(services =>
                {
                    services.AddInfrastructure();

                    // Application
                    services.AddSingleton<LoginAttemptLimiter>();
                    services.AddSingleton<IAuthService, AuthService>();
                    services.AddSingleton<ITaskService, TaskService>();
                    services.AddSingleton<IFocusService, FocusService>();
                    services.AddSingleton<IActivityService, ActivityService>();
                    services.AddSingleton<IFocusTimerService, FocusTimerService>();

                    // Реалізації, яким потрібен Windows (живуть у frontend)
                    services.AddSingleton<INotificationService, WindowsNotificationService>();
                    services.AddSingleton<ISoundPlayer, SystemSoundPlayer>();
                    services.AddSingleton<IAppClock>(AppClock.Instance);
                    services.AddSingleton<IDialogService, WpfDialogService>();
                    services.AddSingleton<IFilePickerService, WpfFilePickerService>();
                    services.AddSingleton<IProcessLauncher, ShellProcessLauncher>();
                    services.AddSingleton<ILocalizer>(UiPreferences.Instance);

                    services.AddTransient<MainViewModel>();
                })
                .Build();

            await _host.StartAsync();

            // Помилки читання/запису settings.json відтепер теж потрапляють у лог і йдуть через IDialogService.
            UiPreferences.Instance.Dialogs = _host.Services.GetRequiredService<IDialogService>();
            UiPreferences.Instance.Logger = _host.Services.GetRequiredService<ILogger<UiPreferences>>();

            var logger = _host.Services.GetRequiredService<ILogger<App>>();
            logger.LogInformation("FocusLab запускається: версія {Version}, ОС {OS}",
                typeof(App).Assembly.GetName().Version, Environment.OSVersion);

            var dbFactory = _host.Services.GetRequiredService<IDbContextFactory<AppDbContext>>();
            await DatabaseInitializer.InitializeAsync(
                dbFactory, logger: _host.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DatabaseInitializer)));

            logger.LogInformation("FocusLab запущено");
        }
        catch (Exception ex)
        {
            _host?.Services.GetService<ILogger<App>>()?.LogCritical(ex, "Не вдалося запустити застосунок");
            _host?.Dispose();
            _host = null;

            MessageBox.Show(
                $"{UiPreferences.Instance.Translate("Не вдалося запустити застосунок")}:\n{UserErrorMessages.Describe(ex, UiPreferences.Instance)}",
                "FocusLab",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        var window = new MainWindow(_host.Services.GetRequiredService<MainViewModel>());
        window.Closing += OnMainWindowClosing;
        MainWindow = window;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        window.Show();
#if DEBUG
        DebugCrashTrigger.RunIfRequested(Dispatcher);
#endif
    }

    /// <summary>Користувач обирає, чи записувати незавершену робочу сесію перед закриттям.</summary>
    private async void OnMainWindowClosing(object? sender, CancelEventArgs e)
    {
        // async void: виняток тут не має «тихо» валити застосунок.
        try
        {
            await HandleClosingAsync(sender, e);
        }
        catch (Exception ex)
        {
            _host?.Services.GetService<ILogger<App>>()?.LogError(ex, "Помилка під час закриття вікна");
            MessageBox.Show(
                UiPreferences.Instance.Translate("Не вдалося завершити фокус-сесію. Застосунок залишився відкритим."),
                "FocusLab",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private async Task HandleClosingAsync(object? sender, CancelEventArgs e)
    {
        if (_closeConfirmed || _host is null)
            return;

        var timer = _host.Services.GetRequiredService<IFocusTimerService>();
        if (!timer.HasActiveSession && timer.PendingUnsavedSessions == 0)
            return;

        e.Cancel = true;
        if (!timer.HasActiveSession)
        {
            var retry = MessageBox.Show(
                UiPreferences.Instance.Translate("Попередню фокус-сесію не вдалося записати.\n\nТак — повторити збереження.\nНі — закрити без збереження цієї сесії.\nСкасувати — продовжити роботу."),
                "FocusLab",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Warning);
            if (retry == MessageBoxResult.Cancel)
                return;

            if (retry == MessageBoxResult.Yes)
            {
                await timer.RetryPendingAsync();
                if (timer.PendingUnsavedSessions > 0)
                {
                    MessageBox.Show(
                        UiPreferences.Instance.Translate("Не вдалося зберегти сесію. Вона залишиться в пам'яті, поки застосунок відкритий."),
                        "FocusLab",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return;
                }
            }

            _closeConfirmed = true;
            (sender as Window)?.Close();
            return;
        }

        var answer = MessageBox.Show(
            UiPreferences.Instance.Translate("Фокус-сесія ще триває.\n\nТак — закрити й зберегти її як перервану.\nНі — закрити без збереження незавершеної сесії.\nСкасувати — продовжити роботу."),
            "FocusLab",
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Warning);
        if (answer == MessageBoxResult.Cancel)
            return;

        try
        {
            await timer.StopAsync(saveInterruptedSession: answer == MessageBoxResult.Yes);
            if (answer == MessageBoxResult.Yes && timer.PendingUnsavedSessions > 0)
            {
                MessageBox.Show(
                    UiPreferences.Instance.Translate("Не вдалося записати перервану сесію. Спробуйте закрити ще раз, щоб повторити збереження."),
                    "FocusLab",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }
        }
        catch (Exception ex)
        {
            _host.Services.GetRequiredService<ILogger<App>>()
                .LogWarning(ex, "Не вдалося зберегти перервану сесію при закритті");
            MessageBox.Show(
                UiPreferences.Instance.Translate("Не вдалося завершити фокус-сесію. Застосунок залишився відкритим."),
                "FocusLab",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return;
        }

        _closeConfirmed = true;
        (sender as Window)?.Close();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _host?.Services.GetRequiredService<ILogger<App>>()
            .LogInformation("FocusLab завершує роботу (код виходу {ExitCode})", e.ApplicationExitCode);

        // Dispose хоста диспозить singleton-и, зокрема сторожовий таймер FocusTimerService,
        // і закриває файловий логер (дописує буфер на диск).
        _host?.Dispose();
        base.OnExit(e);
    }
}

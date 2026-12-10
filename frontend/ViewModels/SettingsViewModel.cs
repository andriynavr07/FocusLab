using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Windows.Input;
using System.Windows.Media;
using FocusLab.Application.Abstractions;
using Frontend.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Frontend.ViewModels;

public class AccentOption : BoardBase
{
    private bool _isSelected;
    private readonly string _name;

    private readonly ILocalizer _localizer;

    public AccentOption(string name, string hex, ILocalizer localizer)
    {
        _name = name;
        _localizer = localizer;
        Hex = hex;
        Color = (Color)ColorConverter.ConvertFromString(hex);
        Brush = new SolidColorBrush(Color);
    }

    public string Name => _localizer.Translate(_name);

    /// <summary>Колір у форматі #RRGGBB — саме його зберігає UiPreferences.</summary>
    public string Hex { get; }
    public Color Color { get; }
    public SolidColorBrush Brush { get; }
    public bool IsSelected { get => _isSelected; set => SetField(ref _isSelected, value); }
    public void RefreshLanguage() => OnPropertyChanged(nameof(Name));
}

public class SettingsViewModel : PageViewModelBase
{
    private static readonly int[] WorkSteps = { 15, 25, 45, 50 };
    private static readonly int[] BreakSteps = { 3, 5, 10, 15 };
    private static readonly int[] SessionSteps = { 2, 3, 4, 6 };

    private string _userName = UserSession.Instance.Name;
    private string _email = UserSession.Instance.Email;
    private string _editName = "", _editEmail = "";
    private string _editError = "";
    private bool _isSavingProfile;
    private bool _isEditOpen, _isDeleteOpen;
    private readonly TimerViewModel _timer;
    private readonly IAuthService _auth;
    private readonly IFilePickerService _filePicker;
    private readonly IProcessLauncher _launcher;
    private readonly IDialogService _dialogs;
    private readonly ILogger<SettingsViewModel> _logger;
    private readonly UiPreferences _preferences;

    public const string SupportUrl = "https://focuslab.app/support";

    public SettingsViewModel(
        TimerViewModel timer,
        IAuthService auth,
        IFilePickerService filePicker,
        IProcessLauncher launcher,
        ILocalizer localizer,
        IDialogService? dialogs = null,
        ILogger<SettingsViewModel>? logger = null,
        UiPreferences? preferences = null)
        : base(localizer)
    {
        _dialogs = dialogs ?? new WpfDialogService();
        _logger = logger ?? NullLogger<SettingsViewModel>.Instance;
        _preferences = preferences ?? UiPreferences.Instance;
        _timer = timer ?? throw new ArgumentNullException(nameof(timer));
        _auth = auth;
        _filePicker = filePicker ?? throw new ArgumentNullException(nameof(filePicker));
        _launcher = launcher ?? throw new ArgumentNullException(nameof(launcher));
        Accents = new ObservableCollection<AccentOption>
        {
            new("Синій", "#3B6EF5", Localizer),
            new("Фіолетовий", "#A855F7", Localizer),
            new("Зелений", "#34B27B", Localizer),
            new("Помаранчевий", "#F0A63A", Localizer),
            new("Червоний", "#E5534B", Localizer)
        };
        // Позначаємо збережений акцент (#129); якщо його немає або він не з цього списку — «Синій».
        var saved = Accents.FirstOrDefault(a => string.Equals(a.Hex, _preferences.AccentColor, StringComparison.OrdinalIgnoreCase));
        (saved ?? Accents[0]).IsSelected = true;

        // Тривалості беремо з TimerViewModel: він читає їх із settings.json (IFocusSettingsProvider.Current)
        // і зберігає зміни. Так обидві сторінки показують те саме значення (#129).
        PropertyChangedEventManager.AddHandler(_timer, OnTimerSettingChanged, string.Empty);

        SelectAccentCommand = new RelayCommand(p => { if (p is AccentOption o) SelectAccent(o); });
        OpenEditCommand = new RelayCommand(_ => { EditName = UserName; EditEmail = Email; EditError = ""; IsEditOpen = true; });
        SaveProfileCommand = new RelayCommand(async _ => await SaveProfileAsync());
        CloseModalsCommand = new RelayCommand(_ => { IsEditOpen = false; IsDeleteOpen = false; });
        OpenDeleteCommand = new RelayCommand(_ => IsDeleteOpen = true);
        ConfirmDeleteCommand = new RelayCommand(_ =>
        {
            IsDeleteOpen = false;
            _dialogs.ShowInfo(
                Localizer.Translate("Видалення акаунта недоступне: цей застосунок зараз використовує локальний демонстраційний профіль."),
                Localizer.Translate("Видалення акаунта"));
        });

        CycleWorkCommand = new RelayCommand(_ => WorkDefault = Next(WorkSteps, WorkDefault));
        CycleBreakCommand = new RelayCommand(_ => BreakDefault = Next(BreakSteps, BreakDefault));
        CycleSessionsCommand = new RelayCommand(_ => SessionsDefault = Next(SessionSteps, SessionsDefault));

        ExportCommand = new RelayCommand(_ => Export());
        OpenSupportCommand = new RelayCommand(_ =>
        {
            try
            {
                _launcher.Open(SupportUrl);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Не вдалося відкрити сторінку підтримки");
                _dialogs.ShowError("Не вдалося відкрити підтримку", ex);
            }
        });
    }

    public ObservableCollection<AccentOption> Accents { get; }
    public string[] Languages => new[] { "Українська", "English" }
        .Select(Localizer.Translate).ToArray();

    public string UserName
    {
        get => _userName;
        set { if (SetField(ref _userName, value)) OnPropertyChanged(nameof(Initials)); }
    }

    public string Email { get => _email; set => SetField(ref _email, value); }

    public string Initials => UserSession.Instance.Initials;

    protected override void OnUserSessionChanged()
    {
        // Профіль змінено/завантажено з БД — підтягуємо ім'я та пошту.
        UserName = UserSession.Instance.Name;
        Email = UserSession.Instance.Email;
        OnPropertyChanged(nameof(Initials));
    }

    /// <summary>Зберігає ім'я та пошту в БД (акаунт, створений під час реєстрації).</summary>
    private async Task SaveProfileAsync()
    {
        if (!CanSaveProfile) return;

        _isSavingProfile = true;
        EditError = "";
        try
        {
            var result = await _auth.UpdateProfileAsync(EditName, EditEmail);
            if (!result.Success)
            {
                EditError = result.Error ?? "Не вдалося зберегти профіль.";
                return;
            }

            // Ім'я та пошта нормалізуються сервісом — читаємо їх назад із БД.
            var profile = await _auth.GetCurrentProfileAsync();
            if (profile is not null)
                UserSession.Instance.SetProfile(profile.Name, profile.Email);
            IsEditOpen = false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Не вдалося зберегти профіль");
            EditError = UserErrorMessages.Describe(ex, Localizer);
        }
        finally
        {
            _isSavingProfile = false;
            OnPropertyChanged(nameof(CanSaveProfile));
        }
    }

    // ----- тема -----
    public bool IsDarkTheme
    {
        get => !IsLightTheme;
        set { if (value && IsLightTheme) SetTheme(false); }
    }

    public bool IsLightThemeSelected
    {
        get => IsLightTheme;
        set { if (value && !IsLightTheme) SetTheme(true); }
    }

    protected override void OnThemeChanged()
    {
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(IsLightThemeSelected));
    }

    private void SelectAccent(AccentOption o)
    {
        foreach (var a in Accents) a.IsSelected = ReferenceEquals(a, o);
        // Застосовує колір і записує його в ui-preferences.json — після перезапуску акцент той самий.
        _preferences.SetAccent(o.Hex);
    }

    // ----- перемикачі -----
    // Як і тривалості, зберігаються через TimerViewModel у settings.json, а FocusTimerService їх враховує (#130).
    public bool NotifyBreaks
    {
        get => _timer.NotifyBreaks;
        set => _timer.NotifyBreaks = value;
    }

    public bool Sounds
    {
        get => _timer.PlaySounds;
        set => _timer.PlaySounds = value;
    }

    // «Сповіщення про завдання» і «Щоденний звіт» ще не реалізовані: у вікні вони вимкнені й позначені «Скоро».
    // Окремих властивостей немає, щоб перемикач не вдавав, ніби щось зберігає.

    // ----- стандартні таймери -----
    // Джерело правди — TimerViewModel (settings.json); сетер передає значення туди, а він зберігає файл.
    public int WorkDefault
    {
        get => (int)Math.Round(_timer.WorkMinutes);
        set => _timer.WorkMinutes = value;
    }

    public int BreakDefault
    {
        get => (int)Math.Round(_timer.ShortBreakMinutes);
        set => _timer.ShortBreakMinutes = value;
    }

    public int SessionsDefault
    {
        get => _timer.SessionsPerRound;
        set => _timer.SessionsPerRound = value;
    }
    public string WorkDefaultText => Uk.Duration(WorkDefault);
    public string BreakDefaultText => Uk.Duration(BreakDefault);
    public string SessionsDefaultText => $"{SessionsDefault} {Uk.Plural(SessionsDefault, "сесія", "сесії", "сесій")}";

    // Значення не з набору (напр. 30 хв із повзунка на сторінці «Таймер») переходить до найближчого більшого кроку.
    private static int Next(int[] steps, int current)
    {
        var index = Array.IndexOf(steps, current);
        if (index >= 0) return steps[(index + 1) % steps.Length];
        return steps.FirstOrDefault(step => step > current, steps[0]);
    }

    private void OnTimerSettingChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(TimerViewModel.WorkMinutes):
                OnPropertyChanged(nameof(WorkDefault));
                OnPropertyChanged(nameof(WorkDefaultText));
                break;
            case nameof(TimerViewModel.ShortBreakMinutes):
                OnPropertyChanged(nameof(BreakDefault));
                OnPropertyChanged(nameof(BreakDefaultText));
                break;
            case nameof(TimerViewModel.SessionsPerRound):
                OnPropertyChanged(nameof(SessionsDefault));
                OnPropertyChanged(nameof(SessionsDefaultText));
                break;
            case nameof(TimerViewModel.PlaySounds):
                OnPropertyChanged(nameof(Sounds));
                break;
            case nameof(TimerViewModel.NotifyBreaks):
                OnPropertyChanged(nameof(NotifyBreaks));
                break;
        }
    }

    public string SelectedLanguage
    {
        get => Localizer.Translate(Localizer.Language);
        set
        {
            var source = Localizer.SourceText(value ?? string.Empty);
            if (source is "Українська" or "English" && source != Localizer.Language)
                UiPreferences.Instance.SetLanguage(source); // зміна мови — глобальне налаштування застосунку
        }
    }

    protected override void OnLanguageChanged()
    {
        OnPropertyChanged(nameof(SelectedLanguage));
        OnPropertyChanged(nameof(Languages));
        OnPropertyChanged(nameof(WorkDefaultText));
        OnPropertyChanged(nameof(BreakDefaultText));
        OnPropertyChanged(nameof(SessionsDefaultText));
        OnPropertyChanged(nameof(VersionText));
        OnPropertyChanged(nameof(EditError));
        foreach (var accent in Accents)
            accent.RefreshLanguage();
    }

    /// <summary>Версія береться зі збірки (&lt;Version&gt; у frontend.csproj), щоб не дублювати її в коді (#133).</summary>
    public string VersionText => string.Format(Localizer.Translate("Версія v{0}"), AppVersion.Current);

    // ----- модалки -----
    public bool IsEditOpen { get => _isEditOpen; set => SetField(ref _isEditOpen, value); }
    public bool IsDeleteOpen { get => _isDeleteOpen; set => SetField(ref _isDeleteOpen, value); }
    public string EditName { get => _editName; set { if (SetField(ref _editName, value)) OnPropertyChanged(nameof(CanSaveProfile)); } }
    public string EditEmail { get => _editEmail; set { if (SetField(ref _editEmail, value)) OnPropertyChanged(nameof(CanSaveProfile)); } }
    public string EditError
    {
        get => Localizer.Translate(_editError);
        private set => SetField(ref _editError, value);
    }
    public bool CanSaveProfile => !_isSavingProfile && EditName.Trim().Length > 0 && EditEmail.Contains('@');

    public ICommand SelectAccentCommand { get; }
    public ICommand OpenEditCommand { get; }
    public ICommand SaveProfileCommand { get; }
    public ICommand CloseModalsCommand { get; }
    public ICommand OpenDeleteCommand { get; }
    public ICommand ConfirmDeleteCommand { get; }
    public ICommand CycleWorkCommand { get; }
    public ICommand CycleBreakCommand { get; }
    public ICommand CycleSessionsCommand { get; }
    public ICommand ExportCommand { get; }
    public ICommand OpenSupportCommand { get; }

    private void Export()
    {
        var path = _filePicker.PickSaveFile("focuslab-settings.json", "JSON|*.json");
        if (string.IsNullOrEmpty(path)) return;

        try
        {
            WriteExport(path);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Диск повний, немає прав на папку, файл відкритий в іншій програмі тощо.
            _logger.LogError(ex, "Не вдалося експортувати налаштування");
            _dialogs.ShowError("Не вдалося експортувати дані", ex);
        }
    }

    private void WriteExport(string path)
    {
        var data = new
        {
            UserName,
            Email,
            Language = SelectedLanguage,
            DarkTheme = IsDarkTheme,
            NotifyBreaks,
            Sounds,
            WorkDefault,
            BreakDefault,
            SessionsDefault
        };

        File.WriteAllText(path, JsonSerializer.Serialize(data, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }));
    }
}

using System.Windows.Input;
using FocusLab.Application.Abstractions;
using Frontend.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Frontend.ViewModels;

public class LoginViewModel : PageViewModelBase
{
    private readonly IAuthService _auth;
    private readonly IDialogService _dialogs;
    private readonly ILogger<LoginViewModel> _logger;
    private readonly Action _onLoginSuccess;
    private string _email = string.Empty;
    private string _password = string.Empty;
    private string _errorMessage = string.Empty;
    private bool _isBusy;
    private bool _rememberMe;

    public event Action? RegisterRequested;

    public string Email
    {
        get => _email;
        set
        {
            _email = value;
            OnPropertyChanged();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public string Password
    {
        get => _password;
        set
        {
            _password = value;
            OnPropertyChanged();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public string ErrorMessage
    {
        get => Localizer.Translate(_errorMessage);
        private set { _errorMessage = value; OnPropertyChanged(); }
    }

    protected override void OnLanguageChanged() => OnPropertyChanged(nameof(ErrorMessage));

    public bool RememberMe
    {
        get => _rememberMe;
        set { _rememberMe = value; OnPropertyChanged(); }
    }

    public ICommand LoginCommand { get; }
    public ICommand NavigateToRegisterCommand { get; }
    public ICommand ForgotPasswordCommand { get; }

    public LoginViewModel(
        IAuthService auth,
        Action onLoginSuccess,
        ILocalizer localizer,
        IDialogService? dialogs = null,
        ILogger<LoginViewModel>? logger = null)
        : base(localizer)
    {
        _auth = auth;
        _dialogs = dialogs ?? new WpfDialogService();
        _logger = logger ?? NullLogger<LoginViewModel>.Instance;
        _onLoginSuccess = onLoginSuccess ?? throw new ArgumentNullException(nameof(onLoginSuccess));
        LoginCommand = new RelayCommand(
            async _ => await LoginAsync(),
            _ => !_isBusy
                 && !string.IsNullOrWhiteSpace(Email)
                 && !string.IsNullOrEmpty(Password));
        NavigateToRegisterCommand = new RelayCommand(_ => RegisterRequested?.Invoke());
        ForgotPasswordCommand = new RelayCommand(_ =>
            _dialogs.ShowInfo(
                Localizer.Translate("Відновлення пароля недоступне для локального акаунта."),
                Localizer.Translate("Відновлення пароля")));
    }

    private async Task LoginAsync()
    {
        ErrorMessage = string.Empty;
        _isBusy = true;
        CommandManager.InvalidateRequerySuggested();

        try
        {
            var result = await _auth.LoginAsync(Email, Password);
            if (result.Success)
                _onLoginSuccess();
            else
                ErrorMessage = result.Error ?? "Невірна пошта або пароль.";
        }
        catch (Exception ex)
        {
            // Подробиці (з текстом SQLite тощо) — лише в лог; користувач бачить зрозуміле повідомлення.
            _logger.LogError(ex, "Не вдалося виконати вхід");
            ErrorMessage = UserErrorMessages.DescribeSource(ex);
        }
        finally
        {
            _isBusy = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }
}

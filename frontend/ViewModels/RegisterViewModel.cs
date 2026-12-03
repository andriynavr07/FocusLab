using System.Windows.Input;
using FocusLab.Application.Abstractions;
using Frontend.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Frontend.ViewModels;

public class RegisterViewModel : PageViewModelBase
{
    private readonly IAuthService _auth;
    private readonly ILogger<RegisterViewModel> _logger;
    private string _name = string.Empty;
    private string _email = string.Empty;
    private string _password = string.Empty;
    private string _confirmPassword = string.Empty;
    private string _errorMessage = string.Empty;
    private bool _isBusy;

    public event Action? Registered;
    public event Action? LoginRequested;

    public string Name { get => _name; set { _name = value; OnPropertyChanged(); } }
    public string Email { get => _email; set { _email = value; OnPropertyChanged(); } }
    public string Password { get => _password; set { _password = value; OnPropertyChanged(); } }
    public string ConfirmPassword { get => _confirmPassword; set { _confirmPassword = value; OnPropertyChanged(); } }
    public string ErrorMessage
    {
        get => Localizer.Translate(_errorMessage);
        private set { _errorMessage = value; OnPropertyChanged(); }
    }

    protected override void OnLanguageChanged() => OnPropertyChanged(nameof(ErrorMessage));

    public ICommand RegisterCommand { get; }
    public ICommand NavigateToLoginCommand { get; }

    public RegisterViewModel(IAuthService auth, ILocalizer localizer, ILogger<RegisterViewModel>? logger = null)
        : base(localizer)
    {
        _auth = auth;
        _logger = logger ?? NullLogger<RegisterViewModel>.Instance;
        RegisterCommand = new RelayCommand(
            async _ => await RegisterAsync(),
            _ => !_isBusy
                 && !string.IsNullOrWhiteSpace(Name)
                 && !string.IsNullOrWhiteSpace(Email)
                 && !string.IsNullOrEmpty(Password));
        NavigateToLoginCommand = new RelayCommand(_ => LoginRequested?.Invoke());
    }

    private async Task RegisterAsync()
    {
        ErrorMessage = string.Empty;
        if (Password != ConfirmPassword)
        {
            ErrorMessage = "Паролі не збігаються.";
            return;
        }

        _isBusy = true;
        CommandManager.InvalidateRequerySuggested();
        try
        {
            // Валідація (довжина пароля, формат пошти) — в AuthService.
            var result = await _auth.RegisterAsync(Name, Email, Password);
            if (result.Success)
                Registered?.Invoke();
            else
                ErrorMessage = result.Error ?? "Не вдалося зареєструватися.";
        }
        catch (Exception ex)
        {
            // Подробиці (з текстом SQLite тощо) — лише в лог; користувач бачить зрозуміле повідомлення.
            _logger.LogError(ex, "Не вдалося зареєструвати акаунт");
            ErrorMessage = UserErrorMessages.DescribeSource(ex);
        }
        finally
        {
            _isBusy = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }
}

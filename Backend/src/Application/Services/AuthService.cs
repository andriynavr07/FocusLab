using System.Net.Mail;
using FocusLab.Application.Abstractions;
using FocusLab.Application.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace FocusLab.Application.Services;

public class AuthService : IAuthService
{
    public const int MinPasswordLength = 8;
    public const string TooManyAttemptsMessage = "Забагато невдалих спроб входу. Спробуйте пізніше.";
    private readonly IAccountRepository _accounts;
    private readonly IPasswordHasher _hasher;
    private readonly ICurrentAccount _current;
    private readonly ILogger<AuthService> _logger;
    private readonly LoginAttemptLimiter _limiter;

    public AuthService(
        IAccountRepository accounts,
        IPasswordHasher hasher,
        ICurrentAccount current,
        LoginAttemptLimiter limiter,
        ILogger<AuthService>? logger = null
        )
    {
        _accounts = accounts;
        _hasher = hasher;
        _current = current;
        _logger = logger ?? NullLogger<AuthService>.Instance;
        _limiter = limiter ?? throw new ArgumentNullException(nameof(limiter));
    }

    public async Task<bool> IsRegisteredAsync(CancellationToken ct = default)
    {
        var local = await _accounts.GetLocalAsync(ct);
        return local is not null && !string.IsNullOrEmpty(local.PasswordHash);
    }

    public async Task<AuthResult> RegisterAsync(string name, string email, string password, CancellationToken ct = default)
    {
        name = name?.Trim() ?? string.Empty;
        email = NormalizeEmail(email);
        // Складність і верхня межа пароля; коротший за мінімум пароль відхиляє перевірка нижче.
        if (Validation.InputValidation.ValidatePasswordStrength(password) is { } passwordError) return AuthResult.Fail(passwordError);

        if (name.Length == 0) return Reject("Реєстрація", "Вкажіть ім'я.");
        if (name.Length > 100) return Reject("Реєстрація", "Ім'я надто довге.");
        if (!IsValidEmail(email)) return Reject("Реєстрація", "Некоректна адреса пошти.");
        if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength)
            return Reject("Реєстрація", $"Пароль має містити щонайменше {MinPasswordLength} символів.");

        var account = await _accounts.GetLocalAsync(ct);
        if (account is null) return Reject("Реєстрація", "Локальний акаунт не знайдено. Перевірте міграції бази.");
        if (!string.IsNullOrEmpty(account.PasswordHash)) return Reject("Реєстрація", "Акаунт уже створено. Увійдіть.");

        account.Username = name;
        account.Email = email;
        account.PasswordHash = _hasher.Hash(password);
        await _accounts.UpdateAsync(account, ct);

        _current.SignIn(account.Id);
        _logger.LogInformation("Реєстрація успішна: акаунт {AccountId}, пошта {Email}",
            account.Id, LogSanitizer.MaskEmail(email));
        return AuthResult.Ok();
    }

    public async Task<AuthResult> LoginAsync(string email, string password, CancellationToken ct = default)
    {
        email = NormalizeEmail(email);

        if (_limiter.IsLocked(email, out _))
        {
            _logger.LogWarning("Вхід заблоковано (забагато спроб) для {Email}", LogSanitizer.MaskEmail(email));
            return AuthResult.Fail(TooManyAttemptsMessage);
        }
        var account = await _accounts.GetByEmailAsync(email, ct);

        if (account is null
            || string.IsNullOrEmpty(account.PasswordHash)
            || !_hasher.Verify(password ?? string.Empty, account.PasswordHash))
        {
            _limiter.RegisterFailure(email);
            // Користувач бачить те саме повідомлення і для «немає пошти», і для «хибний пароль».
            _logger.LogWarning("Невдалий вхід для {Email}", LogSanitizer.MaskEmail(email));
            return AuthResult.Fail("Невірна пошта або пароль.");
        }
        _limiter.Reset(email);
        _current.SignIn(account.Id);
        _logger.LogInformation("Успішний вхід: акаунт {AccountId}", account.Id);
        return AuthResult.Ok();
    }

    public async Task<AccountProfile?> GetCurrentProfileAsync(CancellationToken ct = default)
    {
        var account = await FindCurrentAsync(ct);
        return account is null ? null : new AccountProfile(account.Username, account.Email);
    }

    public async Task<AuthResult> UpdateProfileAsync(string name, string email, CancellationToken ct = default)
    {
        name = name?.Trim() ?? string.Empty;
        email = NormalizeEmail(email);

        if (name.Length == 0) return Reject("Оновлення профілю", "Вкажіть ім'я.");
        if (name.Length > 100) return Reject("Оновлення профілю", "Ім'я надто довге.");
        if (!IsValidEmail(email)) return Reject("Оновлення профілю", "Некоректна адреса пошти.");

        var account = await FindCurrentAsync(ct);
        if (account is null) return Reject("Оновлення профілю", "Користувач не авторизований.");

        var other = await _accounts.GetByEmailAsync(email, ct);
        if (other is not null && other.Id != account.Id)
            return Reject("Оновлення профілю", "Ця пошта вже використовується.");

        account.Username = name;
        account.Email = email;
        await _accounts.UpdateAsync(account, ct);

        _logger.LogInformation("Профіль оновлено: акаунт {AccountId}", account.Id);
        return AuthResult.Ok();
    }

    /// <summary>Логує відмову валідації (без значень, які ввів користувач) і повертає Fail.</summary>
    private AuthResult Reject(string operation, string error)
    {
        _logger.LogWarning("{Operation} відхилено: {Reason}", operation, error);
        return AuthResult.Fail(error);
    }

    private async Task<FocusLab.Domain.Entities.Account?> FindCurrentAsync(CancellationToken ct)
        => _current.AccountId is int id ? await _accounts.GetByIdAsync(id, ct) : null;

    private static string NormalizeEmail(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

    private static bool IsValidEmail(string email) =>
        email.Length <= Validation.InputLimits.MaxEmailLength
        && MailAddress.TryCreate(email, out var addr) && addr.Address == email;
}

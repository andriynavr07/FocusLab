using FocusLab.Application.Abstractions;

namespace FocusLab.Application.Services;

/// <summary>
/// Захист від підбору пароля (brute-force): після <see cref="FreeAttempts"/> невдалих спроб поспіль
/// вхід блокується на <see cref="BaseLockout"/>, далі затримка подвоюється з кожною новою невдачею
/// (до <see cref="MaxLockout"/>). Успішний вхід скидає лічильник; після <see cref="ForgetAfter"/>
/// без спроб лічильник теж забувається.
/// Стан зберігається лише в пам'яті: перезапуск застосунку скидає блокування (відомий ризик,
/// див. documents/security-review.md). Час береться з <see cref="IClock"/>, тож логіку можна тестувати.
/// </summary>
public sealed class LoginAttemptLimiter
{
    public const int FreeAttempts = 5;
    public static readonly TimeSpan BaseLockout = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan MaxLockout = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan ForgetAfter = TimeSpan.FromMinutes(30);

    private sealed record Entry(int Failures, DateTime LastFailureUtc, DateTime LockedUntilUtc);

    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly IClock _clock;

    public LoginAttemptLimiter(IClock clock)
        => _clock = clock ?? throw new ArgumentNullException(nameof(clock));

    /// <summary>Чи заблоковано спроби для ключа (нормалізованої пошти) і скільки лишилось чекати.</summary>
    public bool IsLocked(string key, out TimeSpan remaining)
    {
        lock (_gate)
        {
            var now = _clock.UtcNow;
            if (TryGetActive(key, now, out var entry) && entry.LockedUntilUtc > now)
            {
                remaining = entry.LockedUntilUtc - now;
                return true;
            }
        }

        remaining = TimeSpan.Zero;
        return false;
    }

    /// <summary>Реєструє невдалу спробу; з п'ятої поспіль вмикає (або подовжує) блокування.</summary>
    public void RegisterFailure(string key)
    {
        lock (_gate)
        {
            var now = _clock.UtcNow;
            Prune(now);

            var failures = TryGetActive(key, now, out var entry) ? entry.Failures + 1 : 1;
            var lockedUntil = failures >= FreeAttempts ? now + LockoutFor(failures) : DateTime.MinValue;
            _entries[key] = new Entry(failures, now, lockedUntil);
        }
    }

    /// <summary>Скидає лічильник (успішний вхід).</summary>
    public void Reset(string key)
    {
        lock (_gate)
            _entries.Remove(key);
    }

    private static TimeSpan LockoutFor(int failures)
    {
        // 30 с · 2^n; 2^10 · 30 с уже значно більше за MaxLockout, тож показник обмежуємо.
        var doublings = Math.Min(failures - FreeAttempts, 10);
        var seconds = BaseLockout.TotalSeconds * Math.Pow(2, doublings);
        return TimeSpan.FromSeconds(Math.Min(seconds, MaxLockout.TotalSeconds));
    }

    private bool TryGetActive(string key, DateTime now, out Entry entry)
    {
        if (_entries.TryGetValue(key, out var found))
        {
            if (now - found.LastFailureUtc <= ForgetAfter)
            {
                entry = found;
                return true;
            }

            _entries.Remove(key);
        }

        entry = default!;
        return false;
    }

    private void Prune(DateTime now)
    {
        var stale = _entries
            .Where(pair => now - pair.Value.LastFailureUtc > ForgetAfter)
            .Select(pair => pair.Key)
            .ToList();

        foreach (var key in stale)
            _entries.Remove(key);
    }
}

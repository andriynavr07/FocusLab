# Request changes (повторне рев'ю) — PR #123

Дякую, блокер виправлено: `DashboardViewModel` тепер створюється один раз, CI зелений. Але частину зауважень з минулого рев'ю не закрито, і є кілька нових. Нижче розписано по кроках: **який файл, де саме, що було → що має стати**. Номери рядків вказані за станом гілки `feature/117-logging-events` на коміт `00076c3` («Fixed review»).

> 💡 Кроки 1–7 також зібрані в патч `pr123-review-fixes.patch` (прикріплений до коментаря). Можна застосувати його однією командою (див. розділ «Швидкий шлях» у кінці). Кроки 8 і 10 доведеться зробити руками, а крок 9 — лише примітка, там нічого робити не треба.

---

## Крок 1. `frontend/ViewModels/DashboardViewModel.cs` — порожній `catch` (рядки 432–435)

У конструктор додано `_logger`, але він ніде не використовується. Водночас порожній `catch` при завантаженні статистики лишився, а в #117 це окремий пункт: «прибрати порожні catch або додати LogWarning». Знайди метод, де оновлюється статистика (`while (_activityDirty && !_disposed);`, далі одразу `catch`).

**Було:**
```csharp
        catch
        {
            // Статистика — допоміжна: залишаємо попередні значення, застосунок працює далі.
        }
```

**Має стати:**
```csharp
        catch (Exception ex)
        {
            // Статистика — допоміжна: залишаємо попередні значення, застосунок працює далі.
            _logger.LogWarning(ex, "Не вдалося оновити статистику дашборду, лишаємо попередні значення");
        }
```

---

## Крок 2. `Backend/tests/FocusLab.Application.Tests/AuthServiceLockoutTests.cs` — видалити файл

Це порожній клас, який згенерувала IDE: тільки `using System.Text` і т. п., жодного тесту.

```bash
git rm Backend/tests/FocusLab.Application.Tests/AuthServiceLockoutTests.cs
```

---

## Крок 3. `frontend/Services/TaskBoardStore.cs` — конструктор (рядки 37–40)

Посеред списку параметрів стоїть зайвий порожній рядок.

**Було:**
```csharp
        TaskAttachmentStore? attachments = null,

        ILocalizer? localizer = null,
        ILogger<TaskBoardStore>? logger = null)
```

**Має стати:**
```csharp
        TaskAttachmentStore? attachments = null,
        ILocalizer? localizer = null,
        ILogger<TaskBoardStore>? logger = null)
```

---

## Крок 4. `frontend/ViewModels/MainViewModel.cs` — створення `TaskAttachmentStore` (рядки 106–108)

Аргументи стоять на тому ж відступі, що й сам виклик. Треба зсунути їх на 4 пробіли вправо.

**Було:**
```csharp
        var attachments = new TaskAttachmentStore(
        Path.Combine(AppPaths.Root, "attachments.json"),
        _loggerFactory.CreateLogger<TaskAttachmentStore>());
```

**Має стати:**
```csharp
        var attachments = new TaskAttachmentStore(
            Path.Combine(AppPaths.Root, "attachments.json"),
            _loggerFactory.CreateLogger<TaskAttachmentStore>());
```

---

## Крок 5. `Backend/src/Application/Focus/FocusTimerService.cs` — відступи у двох логах

### 5а. Рядки 239–240 (в обробнику завершення інтервалу)

**Було:**
```csharp
            _logger.LogInformation("Інтервал завершено: {Finished} → {Next}, задача {TaskId}",
    args.Finished, args.Next, args.TaskId);
```

**Має стати:**
```csharp
            _logger.LogInformation("Інтервал завершено: {Finished} → {Next}, задача {TaskId}",
                args.Finished, args.Next, args.TaskId);
```

### 5б. Рядки 291–293 (метод `SaveAsync`, одразу після `await WriteAsync(s);`)

**Було:**
```csharp
            _logger.LogInformation(
    "Фокус-сесію збережено: задача {TaskId}, {Minutes} хв, завершена: {Completed}",
    s.TaskId, s.DurationMinutes, s.IsCompleted);
```

**Має стати:**
```csharp
            _logger.LogInformation(
                "Фокус-сесію збережено: задача {TaskId}, {Minutes} хв, завершена: {Completed}",
                s.TaskId, s.DurationMinutes, s.IsCompleted);
```

---

## Крок 6. `frontend/ViewModels/WorkspaceViewModel.cs` — `using` (рядки 4–6)

`NullLogger` у цьому файлі не використовується, тож `using ...Abstractions` зайвий. Крім того, зник порожній рядок перед `namespace`.

**Було:**
```csharp
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
namespace Frontend.ViewModels;
```

**Має стати:**
```csharp
using Microsoft.Extensions.Logging;

namespace Frontend.ViewModels;
```

---

## Крок 7. `frontend/ViewModels/WorkspaceViewModel.cs` — конструктор (рядки 55–64)

Аргументи `new DashboardViewModel(...)` втратили відступ, а порожній рядок перед `var pages` зник.

**Було:**
```csharp
        _dashboard = new DashboardViewModel(
        _taskStore, _timer, activity ?? throw new ArgumentNullException(nameof(activity)), _catalog,
        filePicker, launcher, loggerFactory?.CreateLogger<DashboardViewModel>());
        ...
        _dashboard.EditTaskRequested += OpenEditTask;
        var pages = new PageViewModelBase[] { _dashboard, _tasks, _calendar, _timer, _settings };
```

**Має стати:**
```csharp
        _dashboard = new DashboardViewModel(
            _taskStore, _timer, activity ?? throw new ArgumentNullException(nameof(activity)), _catalog,
            filePicker, launcher, loggerFactory?.CreateLogger<DashboardViewModel>());
        ...
        _dashboard.EditTaskRequested += OpenEditTask;

        var pages = new PageViewModelBase[] { _dashboard, _tasks, _calendar, _timer, _settings };
```

(Рядки між ними, позначені `...`, не змінюються.)

---

## Крок 8. `LoginAttemptLimiter` — прибрати з PR або підключити

`Backend/src/Application/Services/LoginAttemptLimiter.cs` і `LoginAttemptLimiterTests.cs` до #117 не стосуються і **ніде не викликаються**: `AuthService.LoginAsync` про них не знає, тож захисту від підбору пароля фактично немає. До того ж у `<summary>` є посилання на `documents/security-review.md`, а такого файлу немає.

### Варіант А (рекомендую): винести в окрему задачу або PR

```bash
git rm Backend/src/Application/Services/LoginAttemptLimiter.cs
git rm Backend/tests/FocusLab.Application.Tests/LoginAttemptLimiterTests.cs
```
Код збережи в окремій гілці (наприклад, `feature/login-lockout`) і заведи під нього issue.

### Варіант Б: підключити в цьому PR

**8б-1. `frontend/App.xaml.cs`, блок `ConfigureServices`**, після рядка `services.AddSingleton<IAuthService, AuthService>();` додай:
```csharp
                    services.AddSingleton<LoginAttemptLimiter>();
```

**8б-2. `Backend/src/Application/Services/AuthService.cs`, поле й конструктор.**

**Було:**
```csharp
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        IAccountRepository accounts,
        IPasswordHasher hasher,
        ICurrentAccount current,
        ILogger<AuthService>? logger = null)
    {
        _accounts = accounts;
        _hasher = hasher;
        _current = current;
        _logger = logger ?? NullLogger<AuthService>.Instance;
    }
```

**Має стати:**
```csharp
    private readonly ILogger<AuthService> _logger;
    private readonly LoginAttemptLimiter? _limiter;

    public AuthService(
        IAccountRepository accounts,
        IPasswordHasher hasher,
        ICurrentAccount current,
        ILogger<AuthService>? logger = null,
        LoginAttemptLimiter? limiter = null)
    {
        _accounts = accounts;
        _hasher = hasher;
        _current = current;
        _logger = logger ?? NullLogger<AuthService>.Instance;
        _limiter = limiter;
    }
```

**8б-3. Той самий файл, метод `LoginAsync`.**

**Було:**
```csharp
    public async Task<AuthResult> LoginAsync(string email, string password, CancellationToken ct = default)
    {
        email = NormalizeEmail(email);
        var account = await _accounts.GetByEmailAsync(email, ct);

        if (account is null
            || string.IsNullOrEmpty(account.PasswordHash)
            || !_hasher.Verify(password ?? string.Empty, account.PasswordHash))
        {
            // Користувач бачить те саме повідомлення і для «немає пошти», і для «хибний пароль».
            _logger.LogWarning("Невдалий вхід для {Email}", LogSanitizer.MaskEmail(email));
            return AuthResult.Fail("Невірна пошта або пароль.");
        }

        _current.SignIn(account.Id);
        _logger.LogInformation("Успішний вхід: акаунт {AccountId}", account.Id);
        return AuthResult.Ok();
    }
```

**Має стати:**
```csharp
    public async Task<AuthResult> LoginAsync(string email, string password, CancellationToken ct = default)
    {
        email = NormalizeEmail(email);

        if (_limiter is not null && _limiter.IsLocked(email, out var remaining))
        {
            _logger.LogWarning("Вхід заблоковано для {Email} ще на {Seconds} с",
                LogSanitizer.MaskEmail(email), (int)Math.Ceiling(remaining.TotalSeconds));
            return AuthResult.Fail(
                $"Забагато невдалих спроб. Спробуйте через {(int)Math.Ceiling(remaining.TotalSeconds)} с.");
        }

        var account = await _accounts.GetByEmailAsync(email, ct);

        if (account is null
            || string.IsNullOrEmpty(account.PasswordHash)
            || !_hasher.Verify(password ?? string.Empty, account.PasswordHash))
        {
            _limiter?.RegisterFailure(email);
            // Користувач бачить те саме повідомлення і для «немає пошти», і для «хибний пароль».
            _logger.LogWarning("Невдалий вхід для {Email}", LogSanitizer.MaskEmail(email));
            return AuthResult.Fail("Невірна пошта або пароль.");
        }

        _limiter?.Reset(email);
        _current.SignIn(account.Id);
        _logger.LogInformation("Успішний вхід: акаунт {AccountId}", account.Id);
        return AuthResult.Ok();
    }
```

**8б-4.** У `<summary>` класу `LoginAttemptLimiter` прибери посилання на неіснуючий `documents/security-review.md` або створи цей документ.

**8б-5.** Додай тест в `AuthServiceTests` (або в новий `AuthServiceLockoutTests.cs`, вже з реальним вмістом): після 5 невдалих `LoginAsync` шоста спроба з **правильним** паролем повертає `Fail`, а `_current.SignIn` не викликається.

---

## Крок 9. Запис логів у файл — НЕ робити в цьому PR

Зараз логи нікуди не зберігаються, бо в WPF немає консолі. Але це окрема задача #116, і її вже зроблено в гілці `feature/116-file-logging`: Serilog, `%APPDATA%\FocusLab\logsocuslab-ГГГГММДД.log`, денна ротація, 14 днів, час у UTC. **Serilog у `App.xaml.cs` і `frontend.csproj` не додавай**, інакше після мерджу буде дубль і конфлікт. Нічого робити не треба, просто май на увазі.

---

## Крок 10. Приклади логів для демо (пункт з #117)

Коли #116 буде змерджено в `main`, підтягни його у свою гілку (`git merge origin/main`), запусти застосунок і зроби: невдалий вхід → успішний вхід → створи задачу → зміни її → запусти таймер → зупини → видали задачу → вийди. Скопіюй 3–5 рядків з лог-файлу в новий файл `documents/logging-examples.md`, наприклад:

~~~markdown
# Приклади записів логу (FocusLab)

```
2026-12-03 14:02:11 [WRN] FocusLab.Application.Services.AuthService: Невдалий вхід для o***@example.com
2026-12-03 14:02:19 [INF] FocusLab.Application.Services.AuthService: Успішний вхід: акаунт 1
2026-12-03 14:03:05 [INF] FocusLab.Application.Services.TaskService: Задачу 42 створено (пріоритет High)
2026-12-03 14:03:40 [INF] FocusLab.Application.Focus.FocusTimerService: Таймер запущено: фаза Focus, задача 42
2026-12-03 14:29:01 [INF] FocusLab.Application.Focus.FocusTimerService: Фокус-сесію збережено: задача 42, 25 хв, завершена: True
```

Перевірено: у логах немає паролів, хешів, повної пошти й шляхів до файлів.
~~~

(Це приклад формату, бери реальні рядки зі свого лог-файлу.) Обов'язково переглянь їх очима: **жодних паролів, хешів, повних адрес пошти, шляхів до файлів вкладень**.

---

## Наприкінці

```bash
dotnet format Backend/FocusLab.slnx --verify-no-changes
dotnet build Backend/FocusLab.slnx
dotnet test Backend/FocusLab.slnx
git add -A
git commit -m "Review fixes for #117: dashboard warning log, demo examples, formatting"
git push
```

Відпиши в PR, коли буде готово, і я перегляну ще раз.

---

## Швидкий шлях для кроків 1–7 (патч)

Замість ручних правок з кроків 1–7 можна застосувати прикріплений патч. Поклади `pr123-review-fixes.patch` у корінь репо і виконай:

```bash
git checkout feature/117-logging-events
git pull
git apply --check pr123-review-fixes.patch   # перевірка, що накладається без конфліктів
git apply pr123-review-fixes.patch
git add -A                                   # підхопить і видалення AuthServiceLockoutTests.cs
```

Якщо `git apply --check` лається на whitespace або CRLF, запусти `git apply --ignore-whitespace pr123-review-fixes.patch`. Після цього переходь до кроків 8 і 10.

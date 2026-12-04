# Security review (issue #121)

Дата: 04.12.2026 · Обсяг: `Backend/` (Domain, Application, Infrastructure, тести), `frontend/` (WPF), `.github/workflows/`.

## 1. Підсумок

| # | Пункт задачі | Статус | Примітка |
|---|---|---|---|
| 1 | Пошук секретів у коді та історії git | ✅ код · ⏳ історія | У коді секретів немає. Історію перевіряє gitleaks (розділ 4) |
| 2 | У репозиторії немає `*.db`, `settings.json`, ключів | ✅ за кодом · ⏳ `git ls-files` | Усі дані застосунку пишуться в `%AppData%\FocusLab\`, поза репозиторієм |
| 3 | `.gitignore` | ✅ переглянуто й доповнено | Додано `*.db-journal`, `logs/`, секрети/ключі, локальні JSON; прибрано дублі (розділ 5) |
| 4 | Вразливі NuGet-пакети | ⏳ | Потрібен запуск `dotnet list package --vulnerable --include-transitive` |
| 5 | Зберігання паролів | ✅ + зауваження | PBKDF2-HMAC-SHA256, 210 000 ітерацій; OWASP радить 600 000 (див. 3.5) |
| 6 | SQL лише через EF/параметри | ✅ | Конкатенації користувацьких даних немає |
| 7 | Обмеження спроб входу | ✅ реалізовано | `LoginAttemptLimiter` + 14 тестів |
| 8 | CodeQL / analyzers у CI | ✅ | `.github/workflows/codeql.yml` |
| 9 | Цей звіт | ✅ | |

Умовні позначки: ✅ перевірено за вихідним кодом; ⏳ потребує запуску інструмента на локальній копії репозиторію. Заповни графу «Результат» у розділі 4 і лише тоді закривай пункти 1, 2 і 4.

## 2. Методика

Прочитано вихідні файли проєктів і CI. Шукали: жорстко прописані облікові дані, рядки підключення, токени, ключі, сирий SQL, місця запису файлів на диск, запуск зовнішніх процесів, логування чутливих даних. Інструменти (gitleaks, `dotnet list package`) під час читання коду не запускались.

## 3. Результати

### 3.1 Секрети в коді
- `AppPaths.ConnectionString` — `Data Source=<файл>;Foreign Keys=True`: локальний SQLite, без логіна й пароля.
- `AppDbContextFactory` — `Data Source=focuslab.design.db`, лише для `dotnet ef`. Файл створюється в робочій теці під час міграцій, його не можна комітити (`*.db` у `.gitignore`).
- Сид-акаунт у міграціях: `PasswordHash = ""`, `Email = ""` — не секрет.
- Паролі в тестах (`password123`, `secret1`) — тестові дані.
- `ci.yml` не використовує `secrets.*`, права обмежені `contents: read`.
- Очікувані хибні спрацювання gitleaks/grep: `keyColumn`, `KeyBinding`, `x:Key`, `PasswordBox`, `PasswordHash`.

### 3.2 Файли з даними
`AppPaths` зберігає `focuslab.db` (+ `-wal`, `-shm`), `settings.json`, `ui-preferences.json`, `attachments.json` і `logs/` у `%AppData%\FocusLab\`. У репозиторії їх бути не повинно. Виняток — `focuslab.design.db` (див. 3.1).

### 3.3 Залежності
Прямі пакети: EF Core Sqlite/Design 8.0.11, Microsoft.Extensions.Logging.Abstractions 8.0.2, Microsoft.Extensions.Hosting 8.\*, Microsoft.Toolkit.Uwp.Notifications 7.1.3, тестові пакети (xunit, NSubstitute, FluentAssertions, coverlet).
Спостереження: у `frontend.csproj` версія `Hosting` плаваюча (`8.*`) — збірки не відтворювані; краще зафіксувати версію. Версії NSubstitute/FluentAssertions розходяться між тестовими проєктами (не security, але варто вирівняти). Наявність відомих вразливостей цей огляд не встановлює — це результат команди з розділу 4.

### 3.4 SQL
Сирий SQL у проєкті — лише константи без користувацьких даних:
- `DatabaseInitializer`: `PRAGMA journal_mode=WAL;`
- міграція `AddProjects`: `migrationBuilder.Sql(...)` (одноразова, константна);
- `MigrationsTests`: `INSERT` з літералами (тест).

Усі запити з користувацькими значеннями (`CatalogService`, `TaskRepository`, `AccountRepository`) написані через LINQ, зокрема `ExecuteUpdateAsync`/`ExecuteDeleteAsync`, тобто параметризовані.

### 3.5 Паролі
`Pbkdf2PasswordHasher`: PBKDF2-HMAC-SHA256, сіль 16 байт (`RandomNumberGenerator`), ключ 32 байти, 210 000 ітерацій, формат `v1.<ітерації>.<сіль>.<ключ>`, порівняння через `CryptographicOperations.FixedTimeEquals`, некоректний хеш → `false` без винятку (є тести). Ітерації зберігаються в самому хеші, тому їх можна збільшувати без поломки старих хешів.

**Зауваження.** За OWASP Password Storage Cheat Sheet 210 000 ітерацій — значення для PBKDF2-HMAC-**SHA512**, а для **SHA256** (як у проєкті) рекомендовано щонайменше 600 000. Рекомендація: змінити `Iterations` на `600_000` — старі хеші й далі проходять `Verify`, бо читають ітерації з хешу. За бажанням додати перехешування при успішному вході. Джерело: https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html (числа можуть оновлюватись).

Експорт налаштувань (`SettingsViewModel.Export`) не містить `PasswordHash`. Функція «Запам'ятати мене» не зберігає облікових даних.

### 3.6 Обмеження спроб входу (реалізовано)
`LoginAttemptLimiter` (Application) + перевірка в `AuthService.LoginAsync`:
- 5 невдалих спроб поспіль → блокування 30 с; кожна наступна невдача подвоює затримку, максимум 15 хв;
- під час блокування навіть правильний пароль не приймається, а хеш не перевіряється;
- успішний вхід скидає лічильник; після 30 хв без спроб лічильник забувається;
- ключ — нормалізована пошта (регістр і пробіли не дозволяють обійти); невідома пошта рахується так само, тож адреси не розкриваються;
- час береться з `IClock`; тести: `LoginAttemptLimiterTests` (8), `AuthServiceLockoutTests` (6).

### 3.7 Статичний аналіз
Додано workflow CodeQL (`codeql.yml`, C#, `build-mode: manual`, Windows-раннер через WPF, `codeql-action@v4` — v3 буде оголошено застарілим у грудні 2026). Основний CI вже перевіряє форматування (`dotnet format --verify-no-changes`) і показує попередження `CA*`/`IDE*` при збірці.

## 4. Що виконати локально

Команди (PowerShell, з кореня репозиторію):

```powershell
# 1. Секрети в усій історії (у новіших версіях gitleaks замість detect є: gitleaks git)
gitleaks detect --source . --log-opts="--all" --redact -v

# 2. Підозрілі слова в робочій копії
git grep -nIiE "(secret|token|api[_-]?key|passwd|bearer|private key|AKIA[0-9A-Z]{16})"

# 3. Небажані файли, що зараз під git
git ls-files | Select-String '\.(db|db-shm|db-wal|db-journal|log|pfx|pem|key|env)$|(^|/)(bin|obj)/|ui-preferences|attachments\.json'

# 4. Чи додавались такі файли в історії
git log --all --diff-filter=A --name-only --pretty=format: |
  Select-String '\.(db|db-shm|db-wal|pfx|pem|key|env)$' |
  ForEach-Object { $_.Line } | Sort-Object -Unique

# 5. Вразливі пакети (повтори для кожного .csproj зі FocusLab.slnx, після dotnet restore)
dotnet list Backend/src/Application/FocusLab.Application.csproj package --vulnerable --include-transitive

# 6. Збірка, тести, форматування
dotnet build Backend/FocusLab.slnx -c Release
dotnet test Backend/FocusLab.slnx -c Release
dotnet format Backend/src/Application/FocusLab.Application.csproj --verify-no-changes
```

Результати:

| Перевірка | Результат |
|---|---|
| 1. gitleaks по історії | _заповнити_ |
| 2. git grep | _заповнити_ |
| 3. git ls-files | _заповнити_ |
| 4. історія файлів | _заповнити_ |
| 5. вразливі пакети (по проєктах) | _заповнити_ |
| 6. build / test / format | _заповнити_ |

Якщо gitleaks знайде реальний секрет — його треба ревокувати (видалення з історії недостатньо) і лише потім чистити історію. Якщо `git ls-files` покаже файли, що мають ігноруватись, виконай `git rm --cached <файл>` і закоміть.

## 5. `.gitignore` (актуальний набір)

```gitignore
## Build
bin/
obj/
[Dd]ebug/
[Rr]elease/

## IDE
.vs/
.vscode/
.idea/
*.user
*.suo

## Тестові результати
TestResults/
CoverageReport/

## Локальні БД (SQLite, у т.ч. dotnet ef design-time: focuslab.design.db)
*.db
*.db-shm
*.db-wal
*.db-journal

## Логи
logs/
*.log

## Секрети та локальні дані застосунку
.env
*.pfx
*.pem
*.key
ui-preferences.json
attachments.json
```

## 6. Відомі ризики та обмеження

| Ризик | Оцінка | Коментар |
|---|---|---|
| База SQLite не шифрується | Середній | Пароль захищає лише вхід у UI. Хто має доступ до `%AppData%\FocusLab\focuslab.db`, читає дані напряму. Захист — права профілю ОС, за потреби SQLCipher/BitLocker |
| Блокування входу живе в пам'яті | Низький | Перезапуск застосунку скидає лічильник. Постійне зберігання потребує міграції БД |
| Модель одного локального акаунта | Інформаційно | Сервіси працюють з `Account.LocalAccountId`; автентифікація обмежує лише доступ до інтерфейсу |
| Різний час відповіді для невідомої пошти (немає хешування) | Низький | Теоретична перевірка існування адреси за часом; для локального застосунку неактуально |
| `ShellProcessLauncher` відкриває шлях/URL через ShellExecute | Низький | Вкладення обирає сам користувач, але `attachments.json` редагується вручну. Рекомендація: для посилань дозволяти лише `http`/`https` |
| Пароль у `PasswordBox.Password` — керований рядок | Низький | Обмеження .NET, у логи не потрапляє |
| Текст винятків показується користувачу (`ex.Message`) | Низький | Може розкривати шлях до БД; допустимо для локального застосунку |
| Політика паролів — лише довжина ≥ 8 | Низький | За потреби додати перевірку слабких паролів |
| «Забули пароль» недоступно | Інформаційно | Відновлення — лише скиданням локальної БД |

## 7. Вжиті заходи
PBKDF2 із сіллю й FixedTimeEquals; EF/параметризовані запити; `Foreign Keys=True`; дані поза репозиторієм; мінімальні права CI (`contents: read`); обмеження спроб входу; CodeQL; розширений `.gitignore`.

# Security review (issue #121)

Дата: 04.12.2026, оновлено 10.12.2026 (#146: відомі ризики, вразливі пакети, стан після #119, #120, #129) · Обсяг: `Backend/` (Domain, Application, Infrastructure, тести), `frontend/` (WPF), `.github/workflows/`.

## 1. Підсумок

| # | Пункт задачі | Статус | Примітка |
|---|---|---|---|
| 1 | Пошук секретів у коді та історії git |  код ·  історія | У коді секретів немає. Історію перевіряє gitleaks (розділ 4) |
| 2 | У репозиторії немає `*.db`, `settings.json`, ключів |  за кодом ·  `git ls-files` | Усі дані застосунку пишуться в `%AppData%\FocusLab\`, поза репозиторієм |
| 3 | `.gitignore` | переглянуто й доповнено | Додано `*.db-journal`, `logs/`, секрети/ключі, локальні JSON; прибрано дублі (розділ 5) |
| 4 | Вразливі NuGet-пакети | ⚠️ знайдено 2 (транзитивні) | `SQLitePCLRaw.lib.e_sqlite3` 2.1.6 (High), `System.Drawing.Common` 4.7.0 (Critical), див. 3.3 |
| 5 | Зберігання паролів |  + зауваження | PBKDF2-HMAC-SHA256, 210 000 ітерацій; OWASP радить 600 000 (див. 3.5) |
| 6 | SQL лише через EF/параметри | Є | Конкатенації користувацьких даних немає |
| 7 | Обмеження спроб входу | Є реалізовано | `LoginAttemptLimiter` + 14 тестів |
| 8 | CodeQL / analyzers у CI | Є | `.github/workflows/codeql.yml` |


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
Спостереження: у `frontend.csproj` версія `Hosting` плаваюча (`8.*`) — збірки не відтворювані; краще зафіксувати версію. Версії NSubstitute/FluentAssertions розходяться між тестовими проєктами (не security, але варто вирівняти). Інші прямі пакети: Serilog.Extensions.Logging 8.0.0, Serilog.Sinks.File 6.0.0.

**Результат `dotnet list Backend/FocusLab.slnx package --vulnerable --include-transitive` (10.12.2026):**

| Пакет | Версія | Рівень | Advisory | Звідки | Проєкти |
|---|---|---|---|---|---|
| `SQLitePCLRaw.lib.e_sqlite3` | 2.1.6 | High | [GHSA-2m69-gcr7-jv3q](https://github.com/advisories/GHSA-2m69-gcr7-jv3q) | `Microsoft.EntityFrameworkCore.Sqlite` 8.0.11 | Infrastructure, frontend, усі тестові |
| `System.Drawing.Common` | 4.7.0 | Critical | [GHSA-rxg9-xrhp-64gj](https://github.com/advisories/GHSA-rxg9-xrhp-64gj) | `Microsoft.Toolkit.Uwp.Notifications` 7.1.3 | frontend, Frontend.Tests |

У `Application` і `Domain` вразливих пакетів немає.

Рекомендація (окремий Issue, бо це зміна коду): підняти транзитивні версії явним `PackageReference` на виправлену версію з advisory (`SQLitePCLRaw.bundle_e_sqlite3` у `FocusLab.Infrastructure.csproj`, `System.Drawing.Common` у `frontend.csproj`) або оновити пакети-джерела; після цього повторити команду й переконатися, що тести проходять.

### 3.4 SQL
Сирий SQL у проєкті — лише константи без користувацьких даних:
- `DatabaseInitializer`: `PRAGMA journal_mode=WAL;`
- міграція `AddProjects`: `migrationBuilder.Sql(...)` (одноразова, константна);
- `MigrationsTests`: `INSERT` з літералами (тест).

Усі запити з користувацькими значеннями (`CatalogService`, `TaskRepository`, `AccountRepository`) написані через LINQ, зокрема `ExecuteUpdateAsync`/`ExecuteDeleteAsync`, тобто параметризовані.

### 3.5 Паролі
`Pbkdf2PasswordHasher`: PBKDF2-HMAC-SHA256, сіль 16 байт (`RandomNumberGenerator`), ключ 32 байти, 210 000 ітерацій, формат `v1.<ітерації>.<сіль>.<ключ>`, порівняння через `CryptographicOperations.FixedTimeEquals`, некоректний хеш → `false` без винятку (є тести). Ітерації зберігаються в самому хеші, тому їх можна збільшувати без поломки старих хешів.

**Зауваження.** За OWASP Password Storage Cheat Sheet 210 000 ітерацій — значення для PBKDF2-HMAC-**SHA512**, а для **SHA256** (як у проєкті) рекомендовано щонайменше 600 000. Рекомендація: змінити `Iterations` на `600_000` — старі хеші й далі проходять `Verify`, бо читають ітерації з хешу.

Експорт налаштувань (`SettingsViewModel.Export`) не містить `PasswordHash`. Функції «Запам'ятати мене» немає (прибрано в #129), тож облікові дані між запусками не зберігаються.

Політика паролів (#120): 8–128 символів, щонайменше одна літера й одна цифра (`InputValidation.ValidatePasswordStrength`).

### 3.6 Обмеження спроб входу (реалізовано)
`LoginAttemptLimiter` (Application) + перевірка в `AuthService.LoginAsync`:
- 5 невдалих спроб поспіль → блокування 30 с; кожна наступна невдача подвоює затримку, максимум 15 хв;
- під час блокування навіть правильний пароль не приймається, а хеш не перевіряється;
- успішний вхід скидає лічильник; після 30 хв без спроб лічильник забувається;
- ключ — нормалізована пошта (регістр і пробіли не дозволяють обійти); невідома пошта рахується так само, тож адреси не розкриваються;
- час береться з `IClock`; тести: `LoginAttemptLimiterTests` (8), `AuthServiceLockoutTests` (6).

### 3.7 Статичний аналіз
Додано workflow CodeQL (`codeql.yml`, C#, `build-mode: manual`, Windows-раннер через WPF, `codeql-action@v4` — v3 буде оголошено застарілим у грудні 2026). Основний CI вже перевіряє форматування (`dotnet format --verify-no-changes`) і показує попередження `CA*`/`IDE*` при збірці.


## 4. `.gitignore` (актуальний набір)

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

## 5. Відомі ризики та обмеження

Ризики, які свідомо прийнято для v1.0.0 (локальний застосунок для одного користувача на одному ПК). Оцінка — для цієї моделі загроз: зловмисник без доступу до профілю Windows користувача.

| Ризик | Оцінка | Коментар / як зменшити |
|---|---|---|
| **Дані не шифруються**: `focuslab.db` (задачі, сесії, акаунт), `attachments.json` (шляхи до файлів і посилання), `settings.json`, `ui-preferences.json`, журнали в `logs\` | Середній | Пароль захищає лише вхід в інтерфейс. Хто має доступ до `%AppData%\FocusLab\`, читає дані напряму. Захист — права профілю Windows і BitLocker; у майбутньому SQLCipher для БД |
| **Стан `LoginAttemptLimiter` лише в пам'яті** | Низький | Перезапуск застосунку скидає лічильник невдалих спроб, тож обмеження можна обійти перезапуском. Для постійного блокування потрібна таблиця або поле в БД (міграція) |
| **Немає відновлення пароля** | Інформаційно | Кнопка «Забули пароль?» лише пояснює, що відновлення недоступне. Скинути пароль можна вручну: очистити `password_hash` в таблиці `accounts` (після резервної копії БД), тоді застосунок запропонує реєстрацію для того самого акаунта, дані зберігаються. Будь-хто з доступом до файлу БД може зробити те саме, тож пароль не захищає дані від локального доступу (див. перший рядок) |
| **Єдиний локальний акаунт** | Інформаційно | Сервіси працюють з `Account.LocalAccountId`; кількох користувачів на одному ПК застосунок не розділяє. Видалення акаунта в «Налаштуваннях» недоступне (лише повідомлення) |
| Вразливі транзитивні пакети | Середній | Див. 3.3: `SQLitePCLRaw.lib.e_sqlite3` 2.1.6, `System.Drawing.Common` 4.7.0 |
| Різний час відповіді для невідомої пошти (хеш не обчислюється) | Низький | Теоретична перевірка існування адреси за часом; для локального застосунку неактуально |
| `ShellProcessLauncher` відкриває шлях/URL через ShellExecute | Низький | Посилання дозволені лише `http`/`https` і перевіряються ще раз перед відкриттям (#120), бо `attachments.json` можна змінити вручну. Локальні файли запускаються програмою, асоційованою в Windows |
| Пароль у `PasswordBox.Password` — керований рядок | Низький | Обмеження .NET, у логи не потрапляє |
| Журнали містять технічні деталі | Низький | Користувач бачить повідомлення без `ex.Message` і стеку (#119); подробиці лише в `logs\` у профілі користувача |

## 6. Вжиті заходи
PBKDF2 із сіллю й FixedTimeEquals; політика паролів (літера + цифра, 8–128); EF/параметризовані запити; перевірка вводу й посилань (#120); повідомлення без технічних деталей (#119); `Foreign Keys=True`; дані поза репозиторієм; мінімальні права CI (`contents: read`); обмеження спроб входу; CodeQL; розширений `.gitignore`.

# Інструкція запуску FocusLab

Як встановити готовий реліз, як зібрати й запустити застосунок з коду і де він зберігає дані. Посібник користувача — у [user-guide.md](user-guide.md).

## 1. Вимоги

### Для користувача (готовий реліз)

| Що | Вимога |
|---|---|
| ОС | Windows 10 версії 2004 (збірка 19041) або новіша, Windows 11 |
| Архітектура | x64 |
| .NET | не потрібен: реліз self-contained, runtime уже в архіві |
| Шрифт | Inter (необов'язково: без нього Windows підставить системний шрифт) |
| Мережа | не потрібна. Інтернет потрібен лише для відкриття вкладень-посилань у браузері |

### Для розробника

| Що | Вимога | Навіщо |
|---|---|---|
| .NET SDK | **9.0 або новіший** | рішення має формат `.slnx`, його відкриває лише SDK 9+. Самі проєкти таргетять **.NET 8** (`net8.0`, WPF — `net8.0-windows10.0.19041.0`), SDK 9/10 їх збирає |
| IDE | Visual Studio 2022 (оновлена до версії з підтримкою `.slnx`), Rider або VS Code з C# Dev Kit | старіші версії VS не відкривають `.slnx` |
| ОС | Windows | WPF-застосунок і `FocusLab.Frontend.Tests` працюють лише на Windows. На Linux/macOS можна зібрати й прогнати тести Application/Infrastructure з `-p:EnableWindowsTargeting=true` |
| Git | будь-яка актуальна версія | |

Перевірити SDK:

```powershell
dotnet --list-sdks
```

## 2. Встановлення релізу

1. Відкрийте сторінку [Releases](https://github.com/andriynavr07/FocusLab/releases) і завантажте `FocusLab-<версія>-win-x64.zip`.
2. Розпакуйте архів у будь-яку папку, наприклад `C:\Users\<ім'я>\Apps\FocusLab`.
3. Запустіть `frontend.exe`.
4. Якщо Windows SmartScreen покаже «Windows захистив ваш комп'ютер», натисніть **Докладніше → Виконати все одно** (застосунок не підписаний сертифікатом).

Оновлення: розпакуйте новий архів поверх старого або в нову папку. Дані користувача лежать окремо (розділ 5), тому не зникнуть.

## 3. Збирання з коду

PowerShell, з кореня репозиторію:

```powershell
git clone https://github.com/andriynavr07/FocusLab.git
cd FocusLab

dotnet restore Backend/FocusLab.slnx
dotnet build Backend/FocusLab.slnx --configuration Release
```

Тести (усі три проєкти, на Windows):

```powershell
dotnet test Backend/FocusLab.slnx --configuration Release
```

Перевірка форматування, як у CI (див. [code-quality.md](code-quality.md)):

```powershell
dotnet format Backend/src/Application/FocusLab.Application.csproj --verify-no-changes --severity warn
```

Самодостатня збірка, як у релізі (див. [release.md](release.md)):

```powershell
dotnet publish frontend/frontend.csproj --configuration Release --runtime win-x64 --self-contained true --output publish/FocusLab
```

## 4. Запуск з коду

```powershell
dotnet run --project frontend
```

Або в Visual Studio: відкрити `Backend/FocusLab.slnx`, зробити `frontend` стартовим проєктом, **F5**.

Під час першого запуску застосунок:

1. створює папку `%AppData%\FocusLab\` з `logs\` і порожнім `settings.json`;
2. створює базу `focuslab.db` і застосовує міграції EF Core (на наступних запусках — лише нові міграції);
3. показує **реєстрацію** локального акаунта. Після неї й на всіх наступних запусках — екран **входу**.

Debug-збірка вміє штучно кидати виняток для перевірки глобальних обробників (змінна `FOCUSLAB_TEST_CRASH`), див. [final-testing.md](final-testing.md).

## 5. Де лежать дані й логи

Усе в `%AppData%\FocusLab\` (зазвичай `C:\Users\<ім'я>\AppData\Roaming\FocusLab\`). Відкрити папку: **Win + R** → `%AppData%\FocusLab` → **Enter**.

| Файл / папка | Що в ньому | Хто пише |
|---|---|---|
| `focuslab.db` (+ `focuslab.db-wal`, `focuslab.db-shm`) | SQLite: акаунт (`accounts`, пароль — PBKDF2-хеш), задачі, підзадачі, проєкти, теги, фокус-сесії | EF Core, режим WAL |
| `settings.json` | секція `focus`: тривалості фокусу й перерв, кількість сесій до довгої перерви, автозапуск, збереження перерваних сесій, перемикачі звуків і нагадувань | `JsonFocusSettingsProvider` |
| `ui-preferences.json` | тема, мова інтерфейсу, акцентний колір | `UiPreferences` |
| `attachments.json` | вкладення задач: файли, папки, посилання (шлях або URL, без копій самих файлів) | `TaskAttachmentStore` |
| `logs\focuslab-РРРРММДД.log` | журнал за день (Serilog, UTF-8, час у UTC) | `FileLogging` |
| `logs\startup-errors.log` | помилки до створення логера (дуже ранній збій старту) | `GlobalExceptionHandler` |

Дані не шифруються, див. [security-review.md](security-review.md).

### Переглянути журнал

```powershell
Get-Content "$env:APPDATA\FocusLab\logs\focuslab-$(Get-Date -Format yyyyMMdd).log" -Encoding UTF8 -Wait -Tail 20
```

Windows PowerShell 5.1 без `-Encoding UTF8` покаже кирилицю «кракозябрами».

### Резервна копія і скидання

* **Копія:** закрийте застосунок і скопіюйте всю папку `%AppData%\FocusLab\`.
* **Почати з нуля:** закрийте застосунок і перейменуйте або видаліть папку. Наступний запуск створить нову базу й попросить реєстрацію.
* **Забутий пароль:** відновлення в застосунку немає. Закрийте застосунок, зробіть копію `focuslab.db` і виконайте в будь-якому SQLite-клієнті `UPDATE accounts SET password_hash = '' WHERE id = 1;`. Застосунок покаже реєстрацію для того самого акаунта, задачі й сесії збережуться.

## 6. Типові проблеми

| Симптом | Причина | Що робити |
|---|---|---|
| `dotnet build` не відкриває `FocusLab.slnx` | встановлено лише SDK 8 | встановити .NET SDK 9 або новіший |
| Помилка `NETSDK1100` на Linux/macOS | WPF-проєкт потребує Windows | додати `-p:EnableWindowsTargeting=true` або збирати на Windows |
| «База даних недоступна або заблокована» | `focuslab.db` відкрита в іншій програмі (наприклад, DB Browser) | закрити іншу програму, повторити дію |
| Вхід не приймає навіть правильний пароль | після 5 невдалих спроб вмикається тимчасове блокування (від 30 с до 15 хв) | зачекати або перезапустити застосунок (лічильник живе лише в пам'яті) |
| Немає toast-сповіщень після фокус-сесії | вимкнено в «Налаштуваннях» або в Windows (Параметри → Система → Сповіщення) | увімкнути «Нагадування про перерву» і сповіщення Windows |

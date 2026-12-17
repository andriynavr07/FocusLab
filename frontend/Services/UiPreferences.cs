using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;
using Microsoft.Extensions.Logging;

namespace Frontend.Services;

public sealed class UiPreferences : ILocalizer
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly IReadOnlyDictionary<string, string> EnglishTexts =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["СЬОГОДНІ"] = "TODAY",
            ["ЗАВДАНЬ ЦЬОГО МІСЯЦЯ"] = "TASKS THIS MONTH",
            ["ВИКОНАНО"] = "COMPLETED",
            ["Пн"] = "Mon",
            ["Вт"] = "Tue",
            ["Ср"] = "Wed",
            ["Чт"] = "Thu",
            ["Пт"] = "Fri",
            ["Сб"] = "Sat",
            ["Нд"] = "Sun",
            ["СПРАВИ НА ДЕНЬ"] = "TASKS FOR THE DAY",
            ["Немає завдань на цей день"] = "No tasks for this day",
            ["Порада від FocusLab"] = "A tip from FocusLab",
            ["КАЛЕНДАР"] = "CALENDAR",
            ["ДОШКА ЗАВДАНЬ"] = "TASK BOARD",
            ["Канбан завдань"] = "Task board",
            ["+ Додати завдання"] = "+ Add task",
            ["Додати завдання"] = "Add task",
            ["Знайти завдання"] = "Search tasks",
            ["Немає нових сповіщень"] = "No new notifications",
            ["Скинути фільтри"] = "Reset filters",
            ["Скинути"] = "Reset",
            ["Зупинити"] = "Stop",
            ["Статус"] = "Status",
            ["СТАТУС"] = "STATUS",
            ["ЧАС"] = "TIME",
            ["СФОКУСУВАННЯ"] = "FOCUS",
            ["РОЗКЛАД НА ДЕНЬ"] = "TODAY'S SCHEDULE",
            ["На сьогодні немає запланованих завдань і фокус-сесій"] = "No tasks or focus sessions are scheduled for today",
            ["Деталі завдання"] = "Task details",
            ["Видалити"] = "Delete",
            ["Видалити завдання"] = "Delete task",
            ["Редагувати"] = "Edit",
            ["Перемкнути виконання"] = "Toggle completion",
            ["Пріоритет: {0}"] = "Priority: {0}",
            ["Термін: {0}"] = "Due: {0}",
            ["Оцінка часу: {0}"] = "Time estimate: {0}",
            ["Ресурси: {0}"] = "Resources: {0}",
            ["Ресурси"] = "Resources",
            ["ресурс"] = "resource",
            ["ресурсів"] = "resources",
            ["посилання"] = "link",
            ["посилань"] = "links",
            ["Б"] = "B",
            ["КБ"] = "KB",
            ["МБ"] = "MB",
            ["Локальна папка"] = "Local folder",
            ["Оновлено"] = "Updated",
            ["Оновлено сьогодні"] = "Updated today",
            ["Відкрити"] = "Open",
            ["ФАЙЛИ ТА ПАПКИ"] = "FILES AND FOLDERS",
            ["ЗАКРІПЛЕНІ ПОСИЛАННЯ"] = "PINNED LINKS",
            ["Прикріпити файл"] = "Attach file",
            ["Прикріпити папку"] = "Attach folder",
            ["Прикріпити посилання"] = "Attach link",
            ["введіть пароль"] = "enter password",
            ["повторіть пароль"] = "repeat password",
            ["Натисніть, щоб змінити"] = "Click to change",
            ["{0} завдань"] = "{0} tasks",
            ["Теги:"] = "Tags:",
            ["Налаштування"] = "Settings",
            ["ТАЙМЕР"] = "TIMER",
            ["ЗАВДАННЯ"] = "TASKS",
            ["Фокус-режим"] = "Focus mode",
            ["Почати"] = "Start",
            ["ПАУЗА"] = "PAUSE",
            ["ПОЧАТИ"] = "START",
            ["Пропустити"] = "Skip",
            ["Щоденна ціль фокусу"] = "Daily focus goal",
            ["ХРОНОЛОГІЯ СЬОГОДНІШНІХ СЕСІЙ"] = "TODAY'S SESSION HISTORY",
            ["НАЛАШТУВАННЯ ТАЙМЕРА"] = "TIMER SETTINGS",
            ["Параметри"] = "Options",
            ["Тривалість роботи"] = "Work duration",
            ["Коротка перерва"] = "Short break",
            ["Довга перерва"] = "Long break",
            ["Автозапуск наступної сесії"] = "Automatically start next session",
            ["Зберігати перервану сесію"] = "Save interrupted sessions",
            ["Діє для дострокового скидання таймера."] = "Applies when the timer is stopped early.",
            ["Вийти з фокус-режиму"] = "Exit focus mode",
            ["Звуки природи"] = "Nature sounds",
            ["Білий шум"] = "White noise",
            ["Тиша"] = "Silence",
            ["НАЛАШТУВАННЯ"] = "SETTINGS",
            ["Зовнішній вигляд"] = "Appearance",
            ["Тема інтерфейсу"] = "Interface theme",
            ["Темна"] = "Dark",
            ["Світла"] = "Light",
            ["Акцентний колір"] = "Accent color",
            ["Сповіщення"] = "Notifications",
            ["Сповіщення про завдання"] = "Task notifications",
            ["Нагадування про перерву"] = "Break reminders",
            ["Щоденний звіт"] = "Daily report",
            ["Звуки сповіщень"] = "Notification sounds",
            ["Скоро"] = "Coming soon",
            ["Стандартні таймери"] = "Default timers",
            ["Робота за замовчуванням"] = "Default work duration",
            ["Перерва за замовчуванням"] = "Default break duration",
            ["Кількість сесій"] = "Number of sessions",
            ["Система та приватність"] = "System and privacy",
            ["Мова додатку"] = "App language",
            ["Українська"] = "Ukrainian",
            ["English"] = "English",
            ["Керування даними"] = "Data management",
            ["Експортувати дані"] = "Export data",
            ["Небезпечна зона"] = "Danger zone",
            ["Видалити акаунт"] = "Delete account",
            ["Служба підтримки"] = "Support",
            ["Редагувати профіль"] = "Edit profile",
            ["Ім’я"] = "Name",
            ["Ваше ім’я"] = "Your name",
            ["Скасувати"] = "Cancel",
            ["Зберегти"] = "Save",
            ["Видалити акаунт?"] = "Delete account?",
            ["Так, видалити"] = "Yes, delete",
            ["Головна"] = "Home",
            ["Завдання"] = "Tasks",
            ["Календар"] = "Calendar",
            ["Таймер"] = "Timer",
            ["Вийти з акаунта"] = "Sign out",
            ["ВІТАЄМО!"] = "WELCOME!",
            ["ФОКУСУВАННЯ"] = "FOCUS",
            ["Сплануй свій день"] = "Plan your day",
            ["Працюй, розвивайся, контролюй, але не забувай про відпочинок"] = "Work, grow, stay in control, and remember to rest",
            ["© 2026 FocusLab. Фокусуйся, одна сесія за раз."] = "© 2026 FocusLab. Focus one session at a time.",
            ["авторизуйтесь для фокусування на роботі"] = "Sign in to focus on your work",
            ["заповніть форму для початку фокусування на роботі"] = "Complete the form to start focusing on your work",
            ["Ел. пошта"] = "Email",
            ["Пароль"] = "Password",
            ["Введіть пароль"] = "Enter password",
            ["Забули пароль?"] = "Forgot password?",
            ["Увійти"] = "Sign in",
            ["Ще не зареєстровані?"] = "Don't have an account yet?",
            ["Створити акаунт"] = "Create account",
            ["СТВОРИТИ АКАУНТ"] = "CREATE ACCOUNT",
            ["Імʼя"] = "Name",
            ["Ваше імʼя"] = "Your name",
            ["Підтвердження пароля"] = "Confirm password",
            ["Повторіть пароль"] = "Repeat password",
            ["Зареєструватися"] = "Register",
            ["Вже є акаунт?"] = "Already have an account?",
            ["Світла тема"] = "Light theme",
            ["НАЗВА ЗАВДАННЯ"] = "TASK TITLE",
            ["ПРІОРИТЕТ"] = "PRIORITY",
            ["ТЕРМІН"] = "DUE DATE",
            ["Сортувати за:"] = "Sort by:",
            ["Теги"] = "Tags",
            ["Нічого не знайдено"] = "Nothing found",
            ["Назва * (1–255)"] = "Title * (1–255)",
            ["Введіть назву завдання..."] = "Enter a task title...",
            ["Опис"] = "Description",
            ["Додайте опис (необов'язково)..."] = "Add a description (optional)...",
            ["Чек-лист"] = "Checklist",
            ["Нова підзадача"] = "New subtask",
            ["Додати"] = "Add",
            ["Пріоритет"] = "Priority",
            ["Дата виконання"] = "Due date",
            ["Оцінка часу"] = "Time estimate",
            ["Назва"] = "Name",
            ["Колір"] = "Color",
            ["Закрити"] = "Close",
            ["Новий тег"] = "New tag",
            ["Тегів ще немає. Створіть перший нижче."] = "No tags yet. Create the first one below.",
            ["+ Створити тег"] = "+ Create tag",
            ["Нове завдання"] = "New task",
            ["Редагувати завдання"] = "Edit task",
            ["Зберегти зміни"] = "Save changes",
            ["Створити завдання"] = "Create task",
            ["Усі статуси"] = "All statuses",
            ["Усі пріоритети"] = "All priorities",
            ["Критичний"] = "Critical",
            ["Високий"] = "High",
            ["Середній"] = "Medium",
            ["Низький"] = "Low",
            ["Виконано"] = "Completed",
            ["Виконується"] = "In progress",
            ["На перевірці"] = "In review",
            ["Відкладено"] = "Deferred",
            ["Дедлайном"] = "Due date",
            ["Пріоритетом"] = "Priority",
            ["Датою створення"] = "Creation date",
            ["Назвою"] = "Name",
            ["КРИТИЧНИЙ"] = "CRITICAL",
            ["ВИСОКИЙ"] = "HIGH",
            ["СЕРЕДНІЙ"] = "MEDIUM",
            ["НИЗЬКИЙ"] = "LOW",
            ["До виконання"] = "To do",
            ["У процесі"] = "In progress",
            ["Відкладені"] = "Deferred",
            ["Без оцінки часу"] = "No time estimate",
            ["Фокус-сесію завершено"] = "Focus session finished",
            ["Час для довгої перерви. Ви це заслужили!"] = "Time for a long break. You earned it!",
            ["Час для короткої перерви."] = "Time for a short break.",
            ["Перерва закінчилась"] = "Break is over",
            ["Повертаємось до роботи."] = "Back to work.",
            ["Фокус-сесія"] = "Focus session",
            ["фокусу (перервано)"] = "focus (interrupted)",
            ["фокусу"] = "focus",
            ["ШВИДКІ НАЛАШТУВАННЯ"] = "QUICK SETTINGS",
            ["ФОНОВИЙ ШУМ"] = "BACKGROUND SOUND",
            ["Усі ваші завдання, сесії та налаштування буде видалено без можливості відновлення."] = "All your tasks, sessions, and settings will be permanently deleted.",
            ["Опис не додано"] = "No description added",
            ["Завдання ще не збережено в базі даних. Спробуйте за мить."] = "The task has not been saved to the database yet. Try again in a moment.",
            ["завдання"] = "task",
            ["завдань"] = "tasks",
            ["день"] = "day",
            ["днів"] = "days",
            ["година"] = "hour",
            ["годин"] = "hours",
            ["сесій"] = "sessions",
            ["СЕСІЯ"] = "SESSION",
            ["КОРОТКА ПЕРЕРВА"] = "SHORT BREAK",
            ["ДОВГА ПЕРЕРВА"] = "LONG BREAK",
            ["Задача ще зберігається в базі даних. Спробуйте за мить."] = "The task is still being saved. Try again in a moment.",
            ["Таймер уже працює. Зупиніть його, щоб почати фокус на іншій задачі."] = "The timer is already running. Stop it to focus on another task.",
            ["Задача не вибрана"] = "No task selected",
            ["Без задачі"] = "No task",
            ["Рекомендовано"] = "Recommended",
            ["Довга сесія"] = "Long session",
            ["Швидка сесія"] = "Quick session",
            ["Сьогодні"] = "Today",
            ["Назва не може бути довшою за 255 символів."] = "The title cannot exceed 255 characters.",
            ["Введіть назву завдання."] = "Enter a task title.",
            ["Січень"] = "January",
            ["Лютий"] = "February",
            ["Березень"] = "March",
            ["Квітень"] = "April",
            ["Травень"] = "May",
            ["Червень"] = "June",
            ["Липень"] = "July",
            ["Серпень"] = "August",
            ["Вересень"] = "September",
            ["Жовтень"] = "October",
            ["Листопад"] = "November",
            ["Грудень"] = "December",
            ["Понеділок"] = "Monday",
            ["Вівторок"] = "Tuesday",
            ["Середа"] = "Wednesday",
            ["Четвер"] = "Thursday",
            ["П’ятниця"] = "Friday",
            ["Субота"] = "Saturday",
            ["Неділя"] = "Sunday",
            ["Вільний день. Використайте його для планування або відпочинку."] = "A free day. Use it to plan or rest.",
            ["Рекомендуємо зробити довгу перерву після другої сесії."] = "We recommend taking a long break after the second session.",
            ["Назва завдання не може бути довшою за 255 символів."] = "Task title cannot exceed 255 characters.",
            ["Синій"] = "Blue",
            ["Фіолетовий"] = "Purple",
            ["Зелений"] = "Green",
            ["Помаранчевий"] = "Orange",
            ["Червоний"] = "Red",
            ["Прострочено"] = "Overdue",
            ["Версія v{0}"] = "Version v{0}",
            ["Відновлення пароля недоступне для локального акаунта."] = "Password recovery is unavailable for a local account.",
            ["Відновлення пароля"] = "Password recovery",
            ["Невірна пошта або пароль."] = "Incorrect email or password.",
            ["Забагато невдалих спроб входу. Спробуйте пізніше."] = "Too many failed sign-in attempts. Please try again later.",
            ["Помилка входу"] = "Sign-in error",
            ["Паролі не збігаються."] = "Passwords do not match.",
            ["Не вдалося зареєструватися."] = "Registration failed.",
            ["Помилка реєстрації"] = "Registration error",
            ["Помилка зупинки таймера"] = "Timer stop error",
            ["Налаштування таймера не збережено у файл"] = "Timer settings could not be saved to a file",
            ["Не вдалося зберегти фокус-сесію в базу даних. Дані не втрачено в пам'яті — застосунок повторить спробу після наступної успішної операції."] = "The focus session could not be saved to the database. It is still in memory and the app will retry after the next successful operation.",
            ["Видалення акаунта недоступне: цей застосунок зараз використовує локальний демонстраційний профіль."] = "Account deletion is unavailable because this app currently uses a local demo profile.",
            ["Видалення акаунта"] = "Delete account",
            ["Не вдалося відкрити підтримку"] = "Could not open support",
            ["Помилка збереження"] = "Save error",
            ["Не вдалося зберегти профіль."] = "Could not save the profile.",
            ["Не вдалося запустити застосунок"] = "Could not start the app",
            ["Не вдалося експортувати дані"] = "Could not export the data",
            ["Не вдалося прочитати налаштування вигляду"] = "Could not read the appearance settings",
            ["Не вдалося зберегти налаштування вигляду"] = "Could not save the appearance settings",
            [UserErrorMessages.Database] = "The database is unavailable or locked. Close other programs that use it and try again.",
            [UserErrorMessages.FileNotFound] = "The file or folder was not found. It may have been moved or deleted.",
            [UserErrorMessages.AccessDenied] = "Access to the file or folder is denied. Check the permissions.",
            [UserErrorMessages.FileIo] = "Could not read or write the file. Check the free disk space and whether another program is using it.",
            [UserErrorMessages.CorruptFile] = "The file is damaged or has an invalid format.",
            [UserErrorMessages.NoApplication] = "There is no application installed to open this file.",
            [UserErrorMessages.RecordNotFound] = "The record was not found. It may have already been deleted.",
            ["Не вдалося відкрити робочу область"] = "Could not open the workspace",
            [GlobalExceptionHandler.RecoverableMessage] = "An unexpected error occurred. The app keeps running; details were written to the log.",
            [GlobalExceptionHandler.CriticalMessage] = "A critical error occurred and the app will close. Details were written to the log.",
            ["Не вдалося прочитати акаунт"] = "Could not read the account",
            ["Не вдалося завантажити профіль"] = "Could not load the profile",
            ["Не вдалося завантажити фільтри"] = "Could not load filters",
            ["Не вдалося завантажити теги"] = "Could not load tags",
            ["Видалити завдання «{0}»?"] = "Delete task “{0}”?",
            ["Підтвердження видалення"] = "Confirm deletion",
            ["Видалити тег «{0}»?"] = "Delete tag “{0}”?",
            ["Фокус-сесія ще триває.\n\nТак — закрити й зберегти її як перервану.\nНі — закрити без збереження незавершеної сесії.\nСкасувати — продовжити роботу."] = "A focus session is still running.\n\nYes — close and save it as interrupted.\nNo — close without saving the unfinished session.\nCancel — continue working.",
            ["Попередню фокус-сесію не вдалося записати.\n\nТак — повторити збереження.\nНі — закрити без збереження цієї сесії.\nСкасувати — продовжити роботу."] = "The previous focus session could not be saved.\n\nYes — retry saving.\nNo — close without saving this session.\nCancel — continue working.",
            ["Не вдалося зберегти сесію. Вона залишиться в пам'яті, поки застосунок відкритий."] = "The session could not be saved. It will remain in memory while the app is open.",
            ["Не вдалося записати перервану сесію. Спробуйте закрити ще раз, щоб повторити збереження."] = "The interrupted session could not be saved. Try closing again to retry.",
            ["Не вдалося завершити фокус-сесію. Застосунок залишився відкритим."] = "The focus session could not be stopped. The app remains open.",
            // Валідація вводу (#120): повідомлення з AuthService, TaskService, InputValidation, AttachmentValidator
            ["Вкажіть ім'я."] = "Enter your name.",
            ["Ім'я надто довге."] = "The name is too long.",
            ["Некоректна адреса пошти."] = "Invalid email address.",
            ["Пароль має містити щонайменше 8 символів."] = "The password must be at least 8 characters long.",
            ["Пароль не може бути довшим за 128 символів."] = "The password cannot exceed 128 characters.",
            ["Пароль має містити хоча б одну літеру й одну цифру."] = "The password must contain at least one letter and one digit.",
            ["Локальний акаунт не знайдено. Перевірте міграції бази."] = "Local account not found. Check the database migrations.",
            ["Акаунт уже створено. Увійдіть."] = "The account already exists. Please sign in.",
            ["Користувач не авторизований."] = "The user is not signed in.",
            ["Ця пошта вже використовується."] = "This email is already in use.",
            ["Назва задачі не може бути порожньою."] = "The task title cannot be empty.",
            ["Назва задачі не може бути довшою за 255 символів."] = "The task title cannot exceed 255 characters.",
            ["Назва проєкту не може бути довшою за 100 символів."] = "The project name cannot exceed 100 characters.",
            ["Опис задачі не може бути довшим за 4000 символів."] = "The task description cannot exceed 4000 characters.",
            ["У задачі може бути не більше 50 підзадач."] = "A task can have at most 50 subtasks.",
            ["Назва підзадачі не може бути довшою за 255 символів."] = "A subtask title cannot exceed 255 characters.",
            ["До задачі можна додати не більше 10 тегів."] = "A task can have at most 10 tags.",
            ["Вкажіть адресу посилання."] = "Enter the link address.",
            ["Посилання не може бути довшим за 2048 символів."] = "The link cannot exceed 2048 characters.",
            ["Дозволені лише посилання http:// або https://."] = "Only http:// or https:// links are allowed.",
            ["Шлях до вкладення порожній."] = "The attachment path is empty.",
            ["Шлях до вкладення не може бути довшим за 1024 символів."] = "The attachment path cannot exceed 1024 characters.",
            ["Шлях до вкладення містить недопустимі символи."] = "The attachment path contains invalid characters.",
            ["Назва вкладення не може бути довшою за 255 символів."] = "The attachment name cannot exceed 255 characters.",
            ["Файл не знайдено."] = "File not found.",
            ["Папку не знайдено."] = "Folder not found.",
            ["Не вдалося додати вкладення"] = "Could not add the attachment",
            ["Не вдалося відкрити"] = "Could not open",
            ["Не вдалося зберегти зміни"] = "Could not save changes",
            ["Не вдалося завантажити задачі"] = "Could not load tasks",
        };
    private string? _filePath;
    private bool _isLightTheme;
    private string _language = "Українська";
    private string? _accentColor;

    // internal — щоб тести створювали окремий екземпляр зі своєю папкою, а не чіпали Instance.
    internal UiPreferences() { }

    public static UiPreferences Instance { get; } = new();

    /// <summary>Діалоги для помилок налаштувань. Задаються в App після створення хоста; до цього — стандартні.</summary>
    public IDialogService Dialogs { get; set; } = new WpfDialogService();

    /// <summary>Логер для тих самих помилок (null, поки хост не створено).</summary>
    public ILogger? Logger { get; set; }

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsLightTheme
    {
        get => _isLightTheme;
        private set
        {
            if (_isLightTheme == value) return;
            _isLightTheme = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ThemeButtonText));
        }
    }

    public string Language
    {
        get => _language;
        private set
        {
            if (_language == value) return;
            _language = value;
            var culture = value == "English"
                ? CultureInfo.GetCultureInfo("en-US")
                : CultureInfo.GetCultureInfo("uk-UA");
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
            CultureInfo.DefaultThreadCurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsEnglish));
            OnPropertyChanged(nameof(LanguageButtonText));
        }
    }

    /// <summary>
    /// Акцентний колір у форматі #RRGGBB, обраний у Налаштуваннях (#129).
    /// null — користувач нічого не обирав, діє колір із теми.
    /// </summary>
    public string? AccentColor
    {
        get => _accentColor;
        private set
        {
            if (_accentColor == value) return;
            _accentColor = value;
            OnPropertyChanged();
        }
    }

    public string ThemeButtonText => IsLightTheme ? "Dark" : "Light";
    public string LanguageButtonText => Language == "Українська" ? "EN" : "UA";

    public bool IsEnglish => Language == "English";

    public string Translate(string text) => TranslateTo(Language, text);

    public string SourceText(string text) => SourceTextOf(text);

    /// <summary>Переклад на вказану мову — чиста функція без глобального стану (див. <see cref="FixedLocalizer"/>).</summary>
    public static string TranslateTo(string language, string text)
        => language == "English" && EnglishTexts.TryGetValue(text, out var translation) ? translation : text;

    public static string SourceTextOf(string text)
        => EnglishTexts.FirstOrDefault(pair => pair.Value == text).Key ?? text;

    public void Initialize(string settingsDirectory)
    {
        _filePath = Path.Combine(settingsDirectory, "ui-preferences.json");
        if (!File.Exists(_filePath))
        {
            ThemeManager.Apply(IsLightTheme);
            return;
        }

        try
        {
            var stored = JsonSerializer.Deserialize<PreferenceData>(File.ReadAllText(_filePath));
            if (stored is not null)
            {
                IsLightTheme = stored.IsLightTheme;
                Language = stored.Language == "English" ? "English" : "Українська";
                // Старі файли не мають Accent; некоректне значення (файл змінено вручну) ігноруємо.
                AccentColor = IsValidAccent(stored.Accent) ? stored.Accent!.ToUpperInvariant() : null;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            ReportFailure(ex, "Не вдалося прочитати налаштування вигляду");
        }

        ThemeManager.Apply(IsLightTheme);
        ThemeManager.ApplyAccent(AccentColor);
    }

    public void ToggleTheme()
        => SetTheme(!IsLightTheme);

    public void SetTheme(bool useLightTheme)
    {
        IsLightTheme = useLightTheme;
        ThemeManager.Apply(IsLightTheme);
        Save();
    }

    /// <summary>Застосовує акцентний колір і зберігає його, щоб він лишався після перезапуску (#129).</summary>
    public void SetAccent(string hex)
    {
        if (!IsValidAccent(hex))
            throw new ArgumentException("Колір має бути у форматі #RRGGBB.", nameof(hex));

        AccentColor = hex.ToUpperInvariant();
        ThemeManager.ApplyAccent(AccentColor);
        Save();
    }

    private static bool IsValidAccent(string? hex)
        => hex is not null && Regex.IsMatch(hex, "^#[0-9A-Fa-f]{6}$", RegexOptions.CultureInvariant);

    public void ToggleLanguage()
        => SetLanguage(Language == "Українська" ? "English" : "Українська");

    public void SetLanguage(string language)
    {
        if (language is not ("Українська" or "English"))
            throw new ArgumentOutOfRangeException(nameof(language), language, "Unsupported UI language.");

        Language = language;
        Save();
    }

    private void Save()
    {
        if (_filePath is null) return;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
            var tempPath = _filePath + ".tmp";
            File.WriteAllText(tempPath, JsonSerializer.Serialize(
                new PreferenceData(IsLightTheme, Language, AccentColor), JsonOptions));
            File.Move(tempPath, _filePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ReportFailure(ex, "Не вдалося зберегти налаштування вигляду");
        }
    }

    /// <summary>
    /// Помилка читання/запису settings.json: подробиці — у лог (якщо логер уже створено),
    /// користувачу — зрозуміле повідомлення. Застосунок працює далі зі значеннями за замовчуванням / з пам'яті.
    /// </summary>
    private void ReportFailure(Exception exception, string title)
    {
        Logger?.LogWarning(exception, "{Title}", title);
        Dialogs.ShowWarning($"{Translate(title)}:\n{UserErrorMessages.Describe(exception, this)}", "FocusLab");
    }

    private void OnPropertyChanged([System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private sealed record PreferenceData(bool IsLightTheme, string Language, string? Accent = null);
}

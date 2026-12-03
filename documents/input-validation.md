# Перевірка вхідних даних (#120)

Усі межі зібрані в `Backend/src/Application/Validation/InputLimits.cs`, а перевірки без залежностей від UI чи БД — у `InputValidation.cs`. Сервіси (backend) — остання лінія захисту: вони відхиляють невалідні дані навіть тоді, коли UI їх пропустив. UI перевіряє те саме раніше, щоб показати помилку у формі, а не в діалозі.

Повідомлення про помилки пишуться українською і є ключами словника `UiPreferences.EnglishTexts`, тож в англійському інтерфейсі показується переклад. `WpfDialogService.ShowError` перекладає і заголовок, і текст помилки, а також прибирає службовий суфікс `(Parameter '…')` з `ArgumentException`.

## Точки вводу

| Точка вводу | Де в коді | Що перевіряється | Межа / правило | Реакція |
|---|---|---|---|---|
| Реєстрація: ім'я | `AuthService.RegisterAsync` | не порожнє після Trim, довжина | 1–100 символів | `AuthResult.Fail`, текст під формою |
| Реєстрація / профіль: пошта | `AuthService.IsValidEmail` | формат `MailAddress`, довжина | ≤ 254 символи (RFC 5321), нормалізація Trim + lower | `AuthResult.Fail("Некоректна адреса пошти.")` |
| Реєстрація: пароль | `AuthService.RegisterAsync`, `InputValidation.ValidatePasswordStrength` | мінімум, максимум, складність | 8–128 символів, хоча б одна літера й одна цифра | `AuthResult.Fail` |
| Реєстрація: підтвердження пароля | `RegisterViewModel` | збіг з паролем | — | текст під формою, сервіс не викликається |
| Вхід | `AuthService.LoginAsync` | пара пошта + пароль | однакова відповідь для «немає пошти» і «хибний пароль» | `AuthResult.Fail` |
| Профіль: ім'я | `AuthService.UpdateProfileAsync` | не порожнє, довжина | 1–100 символів | `AuthResult.Fail` |
| Профіль: пошта зайнята | `AuthService.UpdateProfileAsync` | унікальність | — | `AuthResult.Fail("Ця пошта вже використовується.")` |
| Задача: назва | `TaskService.ValidateTitle`, `TasksViewModel.CanCreate`, `MaxLength` у XAML | не порожня, довжина | 1–255 символів | кнопка неактивна / `ArgumentException` |
| Задача: опис | `TaskService.ValidateContent`, `TasksViewModel.ValidateFormContent`, `MaxLength="4000"` | довжина | ≤ 4000 символів | помилка у формі / `ArgumentException` |
| Задача: підзадачі | `TaskService.ValidateContent`, `TasksViewModel.CanAddSubtask` | кількість, довжина назви | ≤ 50 шт., назва ≤ 255 | кнопка «Додати» неактивна / помилка у формі / `ArgumentException` |
| Задача: теги | `TaskService.ValidateContent`, `TasksViewModel.ValidateFormContent` | кількість різних тегів | ≤ 10 (дублікати не рахуються) | помилка у формі / `ArgumentException` |
| Задача: проєкт | `TaskService.NormalizeProject` | довжина | ≤ 100 символів, порожній → null | `ArgumentException` |
| Задача: оцінка часу | `TaskService.NormalizeEstimate` | додатне число | ≤ 0 → null | нормалізація без помилки |
| Каталог: назва проєкту / тегу | `CatalogService.ValidateName` | не порожня, довжина, унікальність | див. `CatalogService` | `ArgumentException` |
| Вкладення: файл | `DashboardViewModel.AttachFile`, `AttachmentValidator.ValidateNew` | існування, довжина шляху й імені, недопустимі символи | шлях ≤ 1024, ім'я ≤ 255 | діалог «Не вдалося додати вкладення», файл пропускається |
| Вкладення: папка | `DashboardViewModel.AttachFolder`, `AttachmentValidator.ValidateNew` | те саме + це саме папка | шлях ≤ 1024, ім'я ≤ 255 | діалог, вкладення не додається |
| Вкладення: посилання | `TaskAttachmentStore.Add`, `AttachmentValidator.Validate`, `InputValidation.ValidateWebLink` | схема, абсолютний URL з хостом, довжина | лише `http`/`https`, ≤ 2048; `file:`, `javascript:`, `data:`, `mailto:`, відносні шляхи відхиляються | `ArgumentException` |
| Відкриття вкладення | `DashboardViewModel.OpenAttachment` | повторна перевірка формату перед `Process.Start` (attachments.json можна змінити вручну) | ті самі правила | діалог, нічого не запускається |
| Налаштування таймера | `JsonFocusSettingsProvider.Normalize` | діапазон при збереженні та читанні файлу | фокус 1–180, коротка перерва 1–60, довга 1–120, сесій до довгої 2–10 | тиха нормалізація (`Math.Clamp`) |
| Налаштування вигляду | `UiPreferences.Initialize` / `SetLanguage` | мова з дозволеного списку, пошкоджений JSON | «Українська» / «English» | невідома мова → українська, помилка читання → попередження |
| Експорт налаштувань | `SettingsViewModel.Export` | шлях обирає системний діалог збереження | — | — |
| Імпорт | — | у застосунку немає імпорту даних | — | — |

## Тести

- `Backend/tests/FocusLab.Application.Tests/InputValidationTests.cs`: посилання (дозволені й заборонені схеми, порожні, задовгі), шляхи (довжина, ім'я, недопустимі символи), пароль (складність, довжина), `AuthService` (слабкий пароль, пошта > 254), `TaskService` (опис, кількість і довжина підзадач, кількість тегів; і створення, і оновлення; значення на межі проходять).
- `Backend/tests/FocusLab.Infrastructure.Tests/FocusSettingsNormalizationTests.cs`: кожне поле таймера нижче й вище за діапазон, `int.MinValue`/`int.MaxValue`, значення, змінені вручну у файлі.
- `Backend/tests/FocusLab.Frontend.Tests/AttachmentValidationTests.cs`: сховище відхиляє `javascript:`/`file:`/локальні шляхи як посилання, існування файлу/папки, `UserMessage` без суфікса параметра, наявність англійських перекладів для повідомлень валідації.

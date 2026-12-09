# Обробка помилок: глобальні обробники

Що відбувається, якщо виняток не перехопив жоден `try/catch` (задача #118).

## Три обробники

Реєструються в конструкторі `App` (`frontend/App.xaml.cs`), тобто до `OnStartup`, тож помилки старту теж потрапляють у лог. Уся політика живе в `GlobalExceptionHandler` (`frontend/Services/GlobalExceptionHandler.cs`).

| Обробник | Де виникає помилка | Що робимо |
|---|---|---|
| `DispatcherUnhandledException` | UI-потік, зокрема `async void`-методи | `e.Handled = true`: застосунок продовжує працювати |
| `AppDomain.CurrentDomain.UnhandledException` | будь-який потік | Пишемо лог і дописуємо його на диск. Процес завершує сам runtime, зупинити це не можна |
| `TaskScheduler.UnobservedTaskException` | `Task`, який ніхто не `await`-нув | `e.SetObserved()`: застосунок продовжує працювати |

У кожному обробнику:

1. Виняток записується в лог **зі стеком** (`Error`, а для критичних — `Critical`). Лог лежить у `%APPDATA%\FocusLab\logs`.
2. Користувач бачить зрозуміле повідомлення **без стеку й `ex.Message`**.
3. Некритична помилка: застосунок працює далі. Критична: застосунок завершується контрольовано (лог дописується на диск, потім `Shutdown(1)`).

Якщо логер ще не створений (помилка на старті), запис іде у `%APPDATA%\FocusLab\logs\startup-errors.log`.

## Що вважається критичним

`OutOfMemoryException`, `AccessViolationException`, `BadImageFormatException`, `InvalidProgramException`, `InsufficientExecutionStackException`, `AppDomainUnloadedException`. Перевіряються й вкладені винятки (`InnerException`, `AggregateException`). Нестандартний стан процесу після таких помилок ненадійний, тому продовжувати роботу небезпечно.

`StackOverflowException` перехопити неможливо: процес завершується без обробників.

## Захист від лавини діалогів

Якщо помилка повторюється в циклі (наприклад, у binding на кожен кадр), користувач не має отримати сотні вікон:

* однакова помилка (тип + текст) показується не частіше ніж раз на 10 секунд;
* не більше 3 діалогів за 30 секунд;
* у лог пишеться **кожне** виникнення, обмежуються лише діалоги;
* для критичних помилок обмежень немає.

## Тексти

Повідомлення мають українську й англійську версії у `UiPreferences` (мова береться з поточних налаштувань):

* `GlobalExceptionHandler.RecoverableMessage`: «Сталася неочікувана помилка. Застосунок продовжує роботу, подробиці записано в журнал.»
* `GlobalExceptionHandler.CriticalMessage`: «Сталася критична помилка, застосунок буде закрито. Подробиці записано в журнал.»

## `async void`

Виняток в `async void` не можна перехопити ззовні, тому такі методи самі обгорнуті в `try/catch`:

| Метод | Що робить при помилці |
|---|---|
| `MainViewModel.Start` | Лог + повідомлення, показує екран входу |
| `MainViewModel.ShowWorkspace` | Лог + повідомлення, повертає на екран входу (`Logout`) |
| `TaskBoardStore.Enqueue` | Помилку збереження показує користувачу; збій самої черги або діалогу лише пишеться в лог |
| `App.OnMainWindowClosing` | Лог + повідомлення, застосунок лишається відкритим |

## Ручна перевірка

Лише для Debug-збірки (`DebugCrashTrigger`, у Release цього коду немає). Після показу головного вікна застосунок штучно кидає виняток:

```powershell
$env:FOCUSLAB_TEST_CRASH = "ui"        # UI-потік: повідомлення, застосунок працює далі
$env:FOCUSLAB_TEST_CRASH = "async"     # виняток з async void
$env:FOCUSLAB_TEST_CRASH = "task"      # неспостережений Task (спрацьовує за ~0,5 с після GC)
$env:FOCUSLAB_TEST_CRASH = "critical"  # критичний: повідомлення і контрольоване закриття
$env:FOCUSLAB_TEST_CRASH = "domain"    # виняток у фоновому потоці: запис у лог, процес завершується
dotnet run --project frontend
Remove-Item Env:FOCUSLAB_TEST_CRASH    # прибрати змінну після перевірки
```

Очікуваний результат: з'являється повідомлення (для `domain` та `critical` — про закриття), а в `%APPDATA%\FocusLab\logs\focuslab-*.log` є запис «Необроблений виняток» зі стеком і текстом `Test ... exception`.

Результати ручної перевірки кожного режиму записуються в [final-testing.md](final-testing.md) (#132).

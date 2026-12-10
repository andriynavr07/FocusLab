# Як випустити реліз (#133)

## 1. Версія

Версія задається **лише** в `frontend/frontend.csproj`:

```xml
<Version>1.0.0</Version>
```

Звідти її беруть сторінка «Налаштування» (`Версія v1.0.0`) і запис у журналі при старті (`AppVersion.Current`). У коді й словнику перекладів версії більше немає.

Для нового релізу: змінити `<Version>`, додати `documents/release-notes/vX.Y.Z.md` з описом змін, змерджити в `main`.

## 2. Тег і GitHub Release

```powershell
git checkout main
git pull
git tag v1.0.0
git push origin v1.0.0
```

Пуш тегу запускає workflow **Release** (`.github/workflows/release.yml`), який:

1. перевіряє, що тег збігається з `<Version>` (інакше падає);
2. збирає рішення й проганяє тести;
3. робить `dotnet publish` для `win-x64`, self-contained (не потребує встановленого .NET);
4. пакує результат у `FocusLab-1.0.0-win-x64.zip`;
5. створює GitHub Release з архівом і текстом з `documents/release-notes/v1.0.0.md`.

Те саме вручну, без CI:

```powershell
dotnet publish frontend/frontend.csproj -c Release -r win-x64 --self-contained true -o publish/FocusLab
Compress-Archive -Path publish/FocusLab/* -DestinationPath FocusLab-1.0.0-win-x64.zip
```

## 3. Перевірка на ПК без Visual Studio

На іншому комп'ютері (або в Windows Sandbox), де немає .NET SDK і Visual Studio:

| Крок | Очікується | Результат |
|---|---|---|
| Розпакувати архів, запустити `frontend.exe` | Застосунок стартує без запиту встановити .NET | |
| Створити акаунт, задачу, запустити фокус на 1 хв | Усе працює, сесія записується | |
| «Налаштування» → внизу версія | `Версія v1.0.0` | |
| `%AppData%\FocusLab\logs\focuslab-*.log` | Є рядок «FocusLab запускається: версія 1.0.0» | |
| Закрити й відкрити знову | Дані, тема, акцент і налаштування таймера збереглися | |

Windows SmartScreen може попередити про невідомого видавця (збірка не підписана): «Докладніше» → «Усе одно запустити».

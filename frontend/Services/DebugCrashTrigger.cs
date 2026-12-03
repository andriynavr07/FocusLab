#if DEBUG
using System.Runtime.CompilerServices;
using System.Windows.Threading;

namespace Frontend.Services;

/// <summary>
/// Лише для Debug-збірки: штучно кидає виняток, щоб вручну перевірити глобальні обробники (#118).
/// Запуск: <c>$env:FOCUSLAB_TEST_CRASH = "ui"; dotnet run --project frontend</c>.
/// Значення: ui, async, task, domain, critical. У Release цього коду немає.
/// </summary>
internal static class DebugCrashTrigger
{
    public const string EnvironmentVariable = "FOCUSLAB_TEST_CRASH";

    public static void RunIfRequested(Dispatcher dispatcher)
    {
        switch (Environment.GetEnvironmentVariable(EnvironmentVariable)?.Trim().ToLowerInvariant())
        {
            case "ui":
                // Dispatcher.UnhandledException: застосунок має продовжити роботу.
                dispatcher.BeginInvoke(new Action(() => throw new InvalidOperationException("Test UI exception")));
                break;
            case "async":
                // async void: виняток потрапляє в SynchronizationContext, тобто теж у Dispatcher.
                ThrowFromAsyncVoid();
                break;
            case "task":
                // TaskScheduler.UnobservedTaskException: виняток спливає під час збирання сміття.
                FaultAndForgetTask();
                _ = Task.Run(async () =>
                {
                    await Task.Delay(500);
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                });
                break;
            case "domain":
                // AppDomain.UnhandledException: виняток у фоновому потоці. Процес завершиться, але лог буде записано.
                new Thread(() => throw new InvalidOperationException("Test domain exception")) { IsBackground = true }.Start();
                break;
            case "critical":
                // Критичний виняток: має з'явитися повідомлення і контрольоване завершення.
                dispatcher.BeginInvoke(new Action(() => throw new OutOfMemoryException("Test critical exception")));
                break;
        }
    }

    private static async void ThrowFromAsyncVoid()
    {
        await Task.Yield();
        throw new InvalidOperationException("Test async void exception");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void FaultAndForgetTask()
        => _ = Task.Run(new Action(() => throw new InvalidOperationException("Test unobserved task exception")));
}
#endif

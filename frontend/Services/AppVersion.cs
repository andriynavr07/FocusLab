using System.Reflection;

namespace Frontend.Services;

/// <summary>
/// Версія застосунку зі збірки. Задається один раз у frontend.csproj (&lt;Version&gt;),
/// тож сторінка «Налаштування», журнал і тег релізу не розходяться (#133).
/// </summary>
public static class AppVersion
{
    /// <summary>Версія у вигляді «1.0.0».</summary>
    public static string Current { get; } = FromAssembly(typeof(AppVersion).Assembly);

    /// <summary>
    /// Бере AssemblyInformationalVersion (там же суфікси на кшталт «-rc.1»), інакше AssemblyVersion
    /// без четвертої цифри. Частину після «+» (хеш коміту, якщо SDK його додав) відкидаємо.
    /// </summary>
    public static string FromAssembly(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
            return informational.Split('+')[0];

        return assembly.GetName().Version?.ToString(3) ?? "0.0.0";
    }
}

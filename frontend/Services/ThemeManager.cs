using System.Windows;
using System.Windows.Media;

namespace Frontend.Services;

public static class ThemeManager
{
    public static void Apply(bool useLightTheme)
    {
        // Без запущеного WPF-застосунку (юніт-тести) застосовувати нема куди.
        if (Application.Current is null) return;

        var resources = Application.Current.Resources.MergedDictionaries;
        var currentTheme = resources.FirstOrDefault(dictionary =>
            dictionary.Source?.OriginalString.EndsWith("Theme.Dark.xaml", StringComparison.OrdinalIgnoreCase) == true
            || dictionary.Source?.OriginalString.EndsWith("Theme.Light.xaml", StringComparison.OrdinalIgnoreCase) == true);

        var theme = new ResourceDictionary
        {
            Source = new Uri(
                useLightTheme ? "Resources/Theme.Light.xaml" : "Resources/Theme.Dark.xaml",
                UriKind.Relative)
        };

        if (currentTheme is null)
            resources.Add(theme);
        else
            resources[resources.IndexOf(currentTheme)] = theme;
    }

    /// <summary>
    /// Перекриває FlAccent/FlAccentSoft з теми обраним кольором. Ресурси верхнього рівня мають пріоритет
    /// над словниками теми, тож акцент не скидається при зміні теми. null — лишаємо колір теми.
    /// </summary>
    public static void ApplyAccent(string? hex)
    {
        if (hex is null || Application.Current is null) return;

        var color = (Color)ColorConverter.ConvertFromString(hex);
        var resources = Application.Current.Resources;
        resources["FlAccent"] = new SolidColorBrush(color);
        resources["FlAccentSoft"] = new SolidColorBrush(Color.FromArgb(0x33, color.R, color.G, color.B));
    }
}

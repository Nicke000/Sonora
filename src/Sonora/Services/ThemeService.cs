using System.Windows;
using System.Windows.Media;

namespace Sonora.Services;

public static class ThemeService
{
    public static string Current { get; private set; } = "dark";
    public static bool IsLight => Current == "light";
    public static event Action? ThemeChanged;

    public static void Apply(string theme)
    {
        theme = string.Equals(theme, "light", StringComparison.OrdinalIgnoreCase) ? "light" : "dark";
        var app = Application.Current;
        if (app == null) return;

        var dictionaries = app.Resources.MergedDictionaries;
        var existing = dictionaries.FirstOrDefault(d =>
            d.Source != null && d.Source.OriginalString.EndsWith("Colors.xaml", StringComparison.OrdinalIgnoreCase));
        if (existing != null) dictionaries.Remove(existing);

        var dict = new ResourceDictionary
        {
            Source = new Uri(theme == "light" ? "Themes/LightColors.xaml" : "Themes/Colors.xaml", UriKind.Relative)
        };
        dictionaries.Insert(0, dict);
        Current = theme;
        ThemeChanged?.Invoke();
    }

    public static Color GetColor(string key, Color fallback)
    {
        try
        {
            if (Application.Current?.TryFindResource(key) is Color color) return color;
            if (Application.Current?.TryFindResource(key) is SolidColorBrush brush) return brush.Color;
        }
        catch { }
        return fallback;
    }

    public static Brush GetBrush(string key, Brush fallback)
    {
        try
        {
            if (Application.Current?.TryFindResource(key) is Brush brush) return brush;
        }
        catch { }
        return fallback;
    }
}

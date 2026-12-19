using System.Windows;
using SonicScrewdriver.Settings;

namespace SonicScrewdriver.UI;

/// <summary>
/// The colour themes. Each one is a resource dictionary of brushes (Themes/*.xaml); the styles use DynamicResource, so swapping the
/// dictionary restyles what is open. The choice is read at startup (rows built in code keep the brushes they were built with).
/// </summary>
public static class ThemeManager
{
    public static IReadOnlyList<string> Ids { get; } = new[] { "dark", "light", "highcontrast" };

    private static ResourceDictionary? _active;

    /// <summary>The theme in use ("dark" until <see cref="Apply"/> runs).</summary>
    public static string Current { get; private set; } = "dark";

    public static string FileFor(string id) => AppSettings.SanitizeTheme(id) switch
    {
        "light" => "Light",
        "highcontrast" => "HighContrast",
        _ => "Dark",
    };

    public static Uri UriFor(string id) => new($"pack://application:,,,/SonicScrewdriver;component/Themes/{FileFor(id)}.xaml", UriKind.Absolute);

    /// <summary>Windows title bar: dark in the dark and high contrast themes.</summary>
    public static bool DarkTitleBar(string id) => AppSettings.SanitizeTheme(id) != "light";

    /// <summary>Puts the theme's brushes in the application resources (replacing the previous theme).</summary>
    public static void Apply(string? id)
    {
        Current = AppSettings.SanitizeTheme(id);
        var app = Application.Current;
        if (app is null) return;
        var merged = app.Resources.MergedDictionaries;
        if (_active is not null) merged.Remove(_active);
        _active = new ResourceDictionary { Source = UriFor(Current) };
        merged.Insert(0, _active);
    }
}

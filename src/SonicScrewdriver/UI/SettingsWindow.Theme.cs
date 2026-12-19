using SonicScrewdriver.Localization;
using SonicScrewdriver.Settings;

namespace SonicScrewdriver.UI;

// The theme choice of the General tab. It is read when the app starts, so a change applies after a restart.
public partial class SettingsWindow
{
    public sealed record ThemeChoice(string Id, string Label);

    private void InitTheme(string? current)
    {
        ThemeBox.ItemTemplate = LabelTemplate();
        ThemeBox.ItemsSource = new[]
        {
            new ThemeChoice("dark", Loc.T("Dark")),
            new ThemeChoice("light", Loc.T("Light")),
            new ThemeChoice("highcontrast", Loc.T("High contrast")),
        };
        ThemeBox.SelectedValue = AppSettings.SanitizeTheme(current);
    }
}

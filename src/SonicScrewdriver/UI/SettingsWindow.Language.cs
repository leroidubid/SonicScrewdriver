using SonicScrewdriver.Localization;
using SonicScrewdriver.Settings;

namespace SonicScrewdriver.UI;

// The language choice of the General tab. It is read when the app starts, so a change applies after a restart.
public partial class SettingsWindow
{
    public sealed record LanguageChoice(string Id, string Label);

    private void InitLanguage(string? current)
    {
        LanguageBox.ItemTemplate = LabelTemplate();
        LanguageBox.ItemsSource = new[]
        {
            new LanguageChoice("auto", Loc.T("Automatic (Windows language)")),
            new LanguageChoice("en", "English"), // language names stay in their own language
            new LanguageChoice("fr", "Français"),
        };
        LanguageBox.SelectedValue = AppSettings.SanitizeLanguage(current);
    }
}

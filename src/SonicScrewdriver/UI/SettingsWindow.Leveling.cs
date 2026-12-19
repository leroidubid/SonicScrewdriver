using System.Windows;
using System.Windows.Controls;
using SonicScrewdriver.Settings;

namespace SonicScrewdriver.UI;

/// <summary>The loudness leveling card: the switch, the strength (Gentle / Normal / Strong) and the apps left alone.</summary>
public partial class SettingsWindow
{
    private readonly List<ComboBox> _levelRows = new();

    private void InitLeveling(AppSettings current)
    {
        var l = current.Leveling;
        LevelBox.IsChecked = l.Enabled;
        LevelStrengthBox.SelectedIndex = Math.Clamp(l.Strength, 0, LevelingSettings.MaxStrength);
        foreach (var exe in l.ExcludedList) AddLevelRow(exe);
        // Leveling watches sound levels: the whole card is greyed out in competitive mode.
        _shortcutOnly.Add(LevelBox);
        _shortcutOnly.Add(LevelHint);
        _shortcutOnly.Add(LevelSettingsPanel);
    }

    private void AddLevel_Click(object sender, RoutedEventArgs e) => AddLevelRow(null);

    private void AddLevelRow(string? exeName)
    {
        var exe = NewExeBox(exeName, "chrome.exe");
        RemovableRow(LevelPanel, () => _levelRows.Remove(exe), exe);
        _levelRows.Add(exe);
    }

    private LevelingSettings ReadLeveling() => new(
        LevelBox.IsChecked == true,
        Math.Max(LevelStrengthBox.SelectedIndex, 0),
        _levelRows.Select(r => BindingRowViewModel.ExeFromLabel(r.Text ?? "")).ToList());
}

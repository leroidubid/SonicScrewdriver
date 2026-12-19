using System.Windows;
using System.Windows.Controls;
using SonicScrewdriver.Audio;
using SonicScrewdriver.Localization;
using SonicScrewdriver.Settings;

namespace SonicScrewdriver.UI;

/// <summary>The "Microphone per app" card: the switch (disabled when no silent input exists), the shortcut and the apps that lose the microphone.</summary>
public partial class SettingsWindow
{
    private readonly List<ComboBox> _appMicRows = new();
    private bool _appMicAvailable = true;

    private void InitAppMic(AppSettings current)
    {
        AppMicBox.Value = current.AppMicMuteHotkey;
        SetupChordBox(AppMicBox, AppMicError);
        foreach (var exe in current.AppMicMuteApps) AddAppMicRow(exe);
        var silent = AppMicEndpoint.Candidates(current); // not measured here: the shortcut checks that the endpoint is silent
        var available = silent.Count > 0;
        AppMicOnBox.IsChecked = available && current.AppMicMuteEnabled;
        AppMicOnBox.IsEnabled = available;
        AppMicStatus.Text = available
            ? Loc.F("Silent input: {0}", silent[0].Name)
            : Loc.T("No silent input available. It needs a spare virtual cable output: Voicemeeter Potato (Out B3 or A5) or VB-Cable that the relay does not use. Voicemeeter Banana has no spare one.");
        _appMicAvailable = available; // the card is greyed out as a whole in competitive mode (Tag="Dim")
    }

    private void ClearAppMic_Click(object sender, RoutedEventArgs e)
    {
        AppMicBox.Value = null;
        AppMicError.Text = "";
    }

    private void AddAppMic_Click(object sender, RoutedEventArgs e) => AddAppMicRow(null);

    private void AddAppMicRow(string? exeName)
    {
        var exe = NewExeBox(exeName, "discord.exe");
        RemovableRow(AppMicPanel, () => _appMicRows.Remove(exe), exe);
        _appMicRows.Add(exe);
    }

    private void ReadAppMic(AppSettings s)
    {
        s.AppMicMuteEnabled = AppMicOnBox.IsChecked == true;
        s.AppMicMuteHotkey = AppMicBox.Value;
        s.AppMicMuteApps = _appMicRows.Select(r => BindingRowViewModel.ExeFromLabel(r.Text ?? "")).Where(x => x.Length > 0).ToList();
    }
}

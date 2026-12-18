using SonicScrewdriver.Audio;
using SonicScrewdriver.Settings;
using SonicScrewdriver.UI;

namespace SonicScrewdriver;

// The setup wizard: opens by itself on a new install (no settings file yet), and on request from the tray menu or the General tab.
public partial class App
{
    /// <summary>True when this start found no settings file (read before the store loads it).</summary>
    private bool _noSettingsFile;

    private void RunFirstSetupIfNeeded()
    {
        if (FirstRunWizard.ShouldShow(!_noSettingsFile, _settings.CompetitiveMode, commandLine: false)) RunSetup(firstRun: true);
    }

    private void RequestSetup()
    {
        if (_settingsWindow is { IsLoaded: true }) { _settingsWindow.Activate(); return; } // its Save would overwrite the wizard's answers
        RunSetup(firstRun: false);
    }

    private bool _setupOpen;

    private void RunSetup(bool firstRun)
    {
        if (_setupOpen) return;
        _setupOpen = true;
        try
        {
            var window = new FirstRunWindow(_settings, cableInstalled: VirtualCables.IsInstalled());
            window.ShowDialog();
            if (window.Finished)
            {
                FirstRunWizard.Apply(_settings, window.Choices);
                RebuildDecider();
                _tray?.SetShortcuts(ShortcutLines(_settings));
                ApplyMicrophone();
                ApplyDeviceNotify();
            }
            // Skipping a first run still writes the file, so the wizard does not come back at every start.
            if (firstRun || window.Finished) TrySave();
        }
        finally { _setupOpen = false; }
    }
}

using System.Windows;
using SonicScrewdriver.Update;
using SonicScrewdriver.Localization;

namespace SonicScrewdriver.UI;

/// <summary>The "Updates" card: manual check, download with checksum, install.</summary>
public partial class SettingsWindow
{
    private readonly UpdateService _updates = new();
    private ReleaseInfo? _release;
    private bool _updateBusy;
    private CancellationTokenSource? _updateCancel;

    /// <summary>The user chose to skip a version (x.y.z): the startup check stops mentioning it.</summary>
    public event Action<string>? UpdateSkipped;

    private void InitUpdates(bool atStart, ReleaseInfo? known)
    {
        UpdatesAtStartBox.IsChecked = atStart;
        UpdateVersionText.Text = Loc.F("Version {0}", UpdateService.CurrentVersion);
        Closed += (_, _) => _updateCancel?.Cancel();
        if (known is not null) ShowAvailable(known);
        RefreshUpdateButtons();
    }

    private bool InCompetitiveMode => CompetitiveBox.IsChecked == true;

    private void RefreshUpdateButtons()
    {
        CheckUpdateButton.IsEnabled = !_updateBusy && !InCompetitiveMode;
        InstallUpdateButton.IsEnabled = !_updateBusy && !InCompetitiveMode;
        if (InCompetitiveMode && !_updateBusy) UpdateStatus.Text = Loc.T("Updates are off in competitive mode.");
        else if (UpdateStatus.Text == Loc.T("Updates are off in competitive mode.")) UpdateStatus.Text = "";
    }

    private void ShowAvailable(ReleaseInfo release)
    {
        _release = release;
        UpdateStatus.Text = Loc.F("Version {0} is available.", release.Version);
        InstallUpdateButton.Content = Loc.F("Install {0}", release.Version);
        InstallUpdateButton.Visibility = Visibility.Visible;
        SkipUpdateButton.Visibility = Visibility.Visible;
        UpdateNotesText.Text = release.Notes ?? "";
        UpdateNotesBox.Visibility = release.Notes is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void HideAvailable()
    {
        _release = null;
        InstallUpdateButton.Visibility = Visibility.Collapsed;
        SkipUpdateButton.Visibility = Visibility.Collapsed;
        UpdateNotesBox.Visibility = Visibility.Collapsed;
    }

    private void SkipUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_release is null) return;
        var version = _release.Version.ToString();
        HideAvailable();
        UpdateStatus.Text = Loc.F("Version {0} skipped. Check for updates still offers it.", version);
        UpdateSkipped?.Invoke(version);
    }

    private async void CheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        _updateBusy = true;
        RefreshUpdateButtons();
        UpdateStatus.Text = Loc.T("Checking…");
        _updateCancel = new CancellationTokenSource();
        try
        {
            var release = await _updates.CheckAsync(_updateCancel.Token);
            if (release is null) { HideAvailable(); UpdateStatus.Text = Loc.T("You have the latest version."); }
            else ShowAvailable(release);
        }
        catch (UpdateException ex) { UpdateStatus.Text = ex.Message; }
        catch (OperationCanceledException) { }
        finally { _updateBusy = false; RefreshUpdateButtons(); }
    }

    private async void InstallUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_release is null) return;
        if (CancelButton.Content as string == Loc.T("Cancel") &&
            MessageBox.Show(this, Loc.T("Unsaved changes in this window will be lost. Install anyway?"),
                "Sonic Screwdriver", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        _updateBusy = true;
        RefreshUpdateButtons();
        UpdateProgress.Value = 0;
        UpdateProgress.Visibility = Visibility.Visible;
        UpdateStatus.Text = Loc.F("Downloading {0}…", _release.Version);
        _updateCancel = new CancellationTokenSource();
        try
        {
            var progress = new Progress<int>(p => UpdateProgress.Value = p);
            // A copy that the installer did not put there (portable) is replaced in place: the installer would install a second copy.
            var portable = !UpdateRelaunch.RunningFromInstall();
            var path = portable
                ? await _updates.DownloadExeAsync(_release, progress, _updateCancel.Token)
                : await _updates.DownloadAsync(_release, progress, _updateCancel.Token);
            UpdateStatus.Text = Loc.T("Checksum verified. Updating…");
            if (portable) UpdateService.ReplaceRunningExe(path);
            else UpdateService.Launch(path);
            Application.Current.Shutdown(); // the installer replaces the exe and starts the app again
        }
        catch (UpdateException ex) { UpdateStatus.Text = ex.Message; }
        catch (OperationCanceledException) { if (!_updateCancel.IsCancellationRequested) UpdateStatus.Text = Loc.T("GitHub did not answer in time."); }
        catch (System.ComponentModel.Win32Exception ex) { UpdateStatus.Text = Loc.F("The installer could not be started: {0}", ex.Message); }
        finally { _updateBusy = false; UpdateProgress.Visibility = Visibility.Collapsed; RefreshUpdateButtons(); }
    }
}

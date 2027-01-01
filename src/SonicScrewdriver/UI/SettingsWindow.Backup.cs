using System.IO;
using System.Windows;
using Microsoft.Win32;
using SonicScrewdriver.Localization;
using SonicScrewdriver.Settings;

namespace SonicScrewdriver.UI;

/// <summary>The "Backup" card: export the settings to a JSON file, import one back (loaded for review, never saved by itself).</summary>
public partial class SettingsWindow
{
    /// <summary>A valid settings file was chosen: the owner reopens this window filled with it.</summary>
    public event Action<AppSettings>? ImportRequested;

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var settings = BuildSettings();
        var errors = ValidateSettings(settings);
        ErrorList.ItemsSource = errors;
        if (errors.Count > 0) return;
        var dialog = new SaveFileDialog
        {
            Title = Loc.T("Export settings"),
            Filter = Loc.T("Settings file (*.json)|*.json"),
            FileName = "SonicScrewdriver-settings.json",
            DefaultExt = ".json",
            OverwritePrompt = true,
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, SettingsTransfer.Export(settings));
            BackupStatus.Text = Loc.F("Settings exported to {0}.", dialog.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            BackupStatus.Text = Loc.F("The file could not be written: {0}", ex.Message);
        }
    }

    private void Diagnostics_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(Diagnostics.Build(BuildSettings(), Update.UpdateService.CurrentVersion));
            BackupStatus.Text = Loc.T("Diagnostic info copied.");
        }
        catch (System.Runtime.InteropServices.COMException ex) // another program holds the clipboard
        {
            ErrorLog.Default.Write("Clipboard", ex);
            BackupStatus.Text = Loc.T("The clipboard is busy: try again.");
        }
    }

    private void Folder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var folder = Path.GetDirectoryName(SettingsStore.DefaultPath)!;
            Directory.CreateDirectory(folder);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex)
        {
            ErrorLog.Default.Write("Open settings folder", ex);
        }
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = Loc.T("Import settings"),
            Filter = Loc.T("Settings file (*.json)|*.json"),
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(this) != true) return;
        string json;
        try
        {
            json = File.ReadAllText(dialog.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorList.ItemsSource = new[] { Loc.F("The file could not be read: {0}", ex.Message) };
            return;
        }
        var result = SettingsTransfer.Import(json);
        if (result.Settings is null)
        {
            ErrorList.ItemsSource = result.Errors.Prepend(Loc.T("Import refused. Nothing was changed.")).ToList();
            return;
        }
        if (CancelButton.Content as string == Loc.T("Cancel") &&
            MessageBox.Show(this, Loc.T("Unsaved changes in this window will be replaced. Import anyway?"),
                "Sonic Screwdriver", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        ImportRequested?.Invoke(result.Settings);
    }
}

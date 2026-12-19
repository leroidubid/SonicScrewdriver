using System.Windows;

namespace SonicScrewdriver.UI;

/// <summary>The "Run setup again" button of the General tab.</summary>
public partial class SettingsWindow
{
    /// <summary>The user asked for the setup wizard: the owner closes this window (so its Save cannot overwrite the answers) and opens it.</summary>
    public event Action? SetupRequested;

    private void Setup_Click(object sender, RoutedEventArgs e) => SetupRequested?.Invoke();
}

using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using SonicScrewdriver.Localization;
using SonicScrewdriver.Settings;
using SonicScrewdriver.Tests.Actions;
using SonicScrewdriver.UI;

namespace SonicScrewdriver.Tests.Localization;

/// <summary>Builds the settings window for real (WPF on an STA thread) and checks that French reaches the XAML texts.</summary>
public class WindowSmokeTests
{
    private static T OnSta<T>(Func<T> work)
    {
        T result = default!;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { result = work(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) throw new InvalidOperationException(error.Message, error);
        return result;
    }

    private static void EnsureApp()
    {
        if (Application.Current is not null) return;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/SonicScrewdriver;component/UI/Theme.xaml") });
    }

    [Fact]
    public void Settings_window_texts_are_french_and_the_folded_cards_keep_their_english_name()
    {
        var (headers, title, folded) = OnSta(() =>
        {
            EnsureApp();
            using var _ = Loc.Use("fr");
            var settings = AppSettings.CreateDefault();
            settings.CollapsedCards = new List<string> { "Free shortcuts" };
            var window = new SettingsWindow(settings, new FakeAudio());
            var tabs = ((TabControl)window.FindName("Tabs")).Items.OfType<TabItem>()
                .Select(t => string.Join(" ", ((Panel)t.Header).Children.OfType<TextBlock>().Select(b => b.Text))).ToList();
            return (tabs, window.Title, window.CollapsedCards);
        });
        Assert.Equal("Sonic Screwdriver — Paramètres", title);
        Assert.Contains(headers, h => h.StartsWith("Raccourcis"));
        Assert.Contains(headers, h => h.StartsWith("Applications et appareils"));
        Assert.Equal(new[] { "Free shortcuts" }, folded);
    }

    [Fact]
    public void Texts_inside_data_templates_and_the_other_windows_are_french()
    {
        var (removeTip, showAgain, quit, setDefault, empty) = OnSta(() =>
        {
            EnsureApp();
            using var _ = Loc.Use("fr");
            var window = new SettingsWindow(AppSettings.CreateDefault(), new FakeAudio());
            var row = (DependencyObject)((ItemsControl)window.FindName("RowsList")).ItemTemplate.LoadContent();
            var remove = FindAll<Button>(row).First(b => b.ToolTip is not null);
            var hidden = FindAll<Button>((DependencyObject)((ItemsControl)window.FindName("HiddenList")).ItemTemplate.LoadContent()).First();
            var menu = new TrayMenuWindow();
            var flyout = new FlyoutWindow(new FakeAudio(), AppSettings.CreateDefault, () => { }, new FakeMedia(), () => null);
            var texts = FindAll<TextBlock>(menu).Select(t => t.Text).ToList();
            return ((string)remove.ToolTip, (string)hidden.Content, texts.Contains("Quitter"),
                "", ((TextBlock)flyout.FindName("EmptyText")).Text);
        });
        Assert.Equal("Supprimer", removeTip);
        Assert.Equal("Réafficher", showAgain);
        Assert.True(quit);
        Assert.Equal("Aucune application ne joue de son.", empty);
    }

    private static IEnumerable<T> FindAll<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T self) yield return self;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var d in FindAll<T>(child)) yield return d;
    }

    [Fact]
    public void First_launch_folds_every_card_and_the_header_switch_drives_the_hidden_one()
    {
        var (folded, empty, switchWorks, headerState) = OnSta(() =>
        {
            EnsureApp();
            var window = new SettingsWindow(AppSettings.CreateDefault(), new FakeAudio()); // CollapsedCards is null
            var open = new SettingsWindow(new AppSettings { CollapsedCards = new List<string>() }, new FakeAudio());
            var duck = (CheckBox)window.FindName("DuckBox");
            var header = FindAll<CheckBox>(window).First(c => c != duck && Equals(c.ToolTip, duck.Content));
            header.IsChecked = true;
            var on = duck.IsChecked == true;
            return (window.CollapsedCards.Count, open.CollapsedCards.Count, on, header.Content as string);
        });
        Assert.True(folded >= 8);
        var all = OnSta(() =>
        {
            EnsureApp();
            var w = new SettingsWindow(AppSettings.CreateDefault(), new FakeAudio());
            var click = new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent);
            FindAll<Button>(w).First(b => (b.Content as string) == "Expand all").RaiseEvent(click);
            var open = w.CollapsedCards.Count;
            FindAll<Button>(w).First(b => (b.Content as string) == "Collapse all").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            return (open, w.CollapsedCards.Count);
        });
        Assert.Equal(0, all.open);
        Assert.Equal(folded, all.Item2);
        Assert.Equal(0, empty);
        Assert.True(switchWorks);
        Assert.Equal("On", headerState);
    }

    [Fact]
    public void Settings_window_stays_english_by_default()
    {
        var title = OnSta(() =>
        {
            EnsureApp();
            return new SettingsWindow(AppSettings.CreateDefault(), new FakeAudio()).Title;
        });
        Assert.Equal("Sonic Screwdriver — Settings", title);
    }

    [Fact]
    public void Relay_card_offers_the_voicemeeter_button_only_when_it_is_installed()
    {
        var (visible, text) = OnSta(() =>
        {
            EnsureApp();
            using var _ = Loc.Use("fr");
            var window = new SettingsWindow(AppSettings.CreateDefault(), new FakeAudio());
            var panel = (StackPanel)window.FindName("VoicemeeterPanel");
            return (panel.Visibility == Visibility.Visible, ((Button)window.FindName("VoicemeeterSetupBtn")).Content?.ToString());
        });
        Assert.Equal(SonicScrewdriver.Audio.VoicemeeterRemote.IsInstalled(), visible);
        Assert.Equal("Configurer Voicemeeter", text);
    }
}

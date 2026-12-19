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
        if (Application.Current is null)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/SonicScrewdriver;component/UI/Theme.xaml") });
        }
        ThemeManager.Apply("dark"); // each test starts from the default theme
    }

    [Theory]
    [InlineData("dark")]
    [InlineData("light")]
    [InlineData("highcontrast")]
    public void Every_window_builds_in_every_theme_and_uses_its_colors(string theme)
    {
        var (settingsBg, flyoutBg, accent, saved) = OnSta(() =>
        {
            EnsureApp();
            ThemeManager.Apply(theme);
            var settings = AppSettings.CreateDefault();
            settings.Theme = theme;
            var window = new SettingsWindow(settings, new FakeAudio());
            _ = new TrayMenuWindow();
            _ = new OsdWindow();
            _ = new FlyoutWindow(new FakeAudio(), AppSettings.CreateDefault, () => { }, new FakeMedia(), () => null);
            var chosen = ((ComboBox)window.FindName("ThemeBox")).SelectedValue as string;
            return (((System.Windows.Media.SolidColorBrush)window.Background).Color, ((System.Windows.Media.SolidColorBrush)Application.Current.FindResource("BgBrush")).Color,
                    ((System.Windows.Media.SolidColorBrush)Application.Current.FindResource("AccentBrush")).Color, chosen);
        });
        Assert.Equal(theme, saved);
        var (wantBg, wantAccent) = theme switch
        {
            "light" => ("#FFF3F3F5", "#FF0060C0"),
            "highcontrast" => ("#FF000000", "#FFFFFF00"),
            _ => ("#FF18181A", "#FF0A84FF"),
        };
        Assert.Equal(wantBg, settingsBg.ToString());
        Assert.Equal(wantAccent, accent.ToString());
        Assert.Equal(theme == "dark" ? "#F21F1F1F" : theme == "light" ? "#F2FAFAFB" : "#FF000000", flyoutBg.ToString());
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

    private static bool Shown(FrameworkElement e)
    {
        for (DependencyObject? d = e; d is not null; d = LogicalTreeHelper.GetParent(d))
            if (d is UIElement { Visibility: not Visibility.Visible } and not Window) return false; // a window is Hidden until shown
        return true;
    }

    [Fact]
    public void Search_filters_cards_unfolds_matches_and_restores_the_saved_folds()
    {
        var r = OnSta(() =>
        {
            EnsureApp();
            using var _ = Loc.Use("fr");
            var settings = AppSettings.CreateDefault();
            settings.CollapsedCards = new List<string> { "Automatic ducking" };
            settings.ShowAdvancedSettings = true;
            var w = new SettingsWindow(settings, new FakeAudio());
            var duckBox = (FrameworkElement)w.FindName("DuckToBox");
            var rows = (FrameworkElement)w.FindName("FreePanel");
            var before = (Shown(duckBox), Shown(rows));
            w.SearchText = "ATTENUATION"; // French title, no accent, other case
            var during = (Shown(duckBox), Shown(rows), w.CollapsedCards.ToList());
            w.SearchText = "zzzqq";
            var none = FindAll<TextBlock>(w).Count(t => t.Text == "Aucun résultat" && t.Visibility == Visibility.Visible);
            FindAll<Button>(w).First(b => b.Name == "SearchClearButton").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            var after = (Shown(duckBox), Shown(rows), w.SearchText, w.CollapsedCards.ToList());
            var noneAfter = FindAll<TextBlock>(w).Count(t => t.Text == "Aucun résultat" && t.Visibility == Visibility.Visible);
            return (before, during, none, after, noneAfter);
        });
        Assert.Equal((false, true), r.before);
        Assert.True(r.during.Item1);       // folded card matching the search is shown open
        Assert.False(r.during.Item2);      // card without a match is hidden
        Assert.Equal(new[] { "Automatic ducking" }, r.during.Item3); // the saved fold state is not touched
        Assert.Equal(5, r.none);           // every tab says "No results"
        Assert.False(r.after.Item1);       // saved fold is back
        Assert.True(r.after.Item2);
        Assert.Equal("", r.after.Item3);
        Assert.Equal(new[] { "Automatic ducking" }, r.after.Item4);
        Assert.Equal(0, r.noneAfter);
    }

    [Fact]
    public void Advanced_cards_and_tabs_stay_hidden_until_the_switch_or_a_search_shows_them()
    {
        var r = OnSta(() =>
        {
            EnsureApp();
            var settings = AppSettings.CreateDefault();
            settings.CollapsedCards = new List<string>(); // nothing folded: only the advanced switch decides
            var w = new SettingsWindow(settings, new FakeAudio());
            var rows = (FrameworkElement)w.FindName("FreePanel");        // "Free shortcuts": advanced
            var shortcuts = (FrameworkElement)w.FindName("RowsList");    // "Shortcuts": basic
            var routingTab = (TabItem)w.FindName("TabRouting");          // only advanced cards
            var hidden = (Shown(rows), Shown(shortcuts), routingTab.Visibility);
            w.SearchText = "free";
            var searching = Shown(rows);
            w.SearchText = "";
            ((CheckBox)w.FindName("AdvancedBox")).IsChecked = true;
            return (hidden, searching, Shown(rows), routingTab.Visibility);
        });
        Assert.Equal((false, true, Visibility.Collapsed), r.hidden);
        Assert.True(r.searching);
        Assert.True(r.Item3);
        Assert.Equal(Visibility.Visible, r.Item4);
    }

    [Fact]
    public void A_card_greyed_out_in_competitive_mode_can_still_be_folded_and_unfolded()
    {
        var r = OnSta(() =>
        {
            EnsureApp();
            var settings = AppSettings.CreateDefault();
            settings.CompetitiveMode = true;
            var w = new SettingsWindow(settings, new FakeAudio());
            var title = FindAll<TextBlock>(w).First(t => t.Text == "Mute everything");
            var box = (FrameworkElement)w.FindName("MuteAllBox");
            var cardTitle = (Style)w.FindResource("CardTitle");
            var disabledTitles = FindAll<TextBlock>(w).Where(t => ReferenceEquals(t.Style, cardTitle) && !t.IsEnabled).Select(t => t.Text).ToList();
            return (title.IsEnabled, box.IsEnabled, disabledTitles);
        });
        Assert.True(r.Item1);   // the title (the fold click) stays enabled
        Assert.False(r.Item2);  // the options of the card are greyed out
        Assert.True(r.Item3.Count == 0, "Card titles that cannot be clicked: " + string.Join(", ", r.Item3));
    }

    [Fact]
    public void No_unfolded_card_is_empty()
    {
        var r = OnSta(() =>
        {
            EnsureApp();
            var s = AppSettings.CreateDefault();
            s.CollapsedCards = new List<string>();
            s.ShowAdvancedSettings = true;
            var w = new SettingsWindow(s, new FakeAudio());
            var f = typeof(SettingsWindow).GetField("_cards", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            var empty = new List<string>();
            foreach (var item in (System.Collections.IEnumerable)f.GetValue(w)!)
            {
                var card = (Border)item.GetType().GetField("Item1")!.GetValue(item)!;
                var name = (string)item.GetType().GetField("Item2")!.GetValue(item)!;
                var content = card.Child is Grid g ? g.Children.OfType<StackPanel>().First() : (StackPanel)card.Child;
                if (!HasVisibleContent(content.Children[^1])) empty.Add(name);
            }
            return empty;
        });
        Assert.True(r.Count == 0, "Unfolded cards with nothing to show: " + string.Join(", ", r));
    }

    private static bool HasVisibleContent(DependencyObject d)
    {
        if (d is UIElement { Visibility: not Visibility.Visible }) return false;
        if (d is TextBlock { Text.Length: > 0 }) return true;
        if (d is Control and not ContentControl) return true;
        if (d is ContentControl { Content: string }) return true;
        return LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().Any(HasVisibleContent);
    }

    [Fact]
    public void Search_does_not_mark_the_window_as_modified()
    {
        var content = OnSta(() =>
        {
            EnsureApp();
            var w = new SettingsWindow(AppSettings.CreateDefault(), new FakeAudio());
            w.SearchText = "mute";
            return ((Button)w.FindName("CancelButton")).Content as string;
        });
        Assert.Equal("Close", content);
    }

    [Fact]
    public void Setup_wizard_builds_in_french_walks_the_steps_and_reports_its_choices()
    {
        var r = OnSta(() =>
        {
            EnsureApp();
            using var _ = Loc.Use("fr");
            var w = new FirstRunWindow(AppSettings.CreateDefault(), cableInstalled: false);
            var texts = new List<string> { w.Title };
            string Body() => string.Join("|", FindAll<TextBlock>(w).Select(t => t.Text));
            var click = new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent);
            void Press(string name) => FindAll<Button>(w).First(b => b.Name == name).RaiseEvent(click);
            texts.Add(Body());
            Press("NextButton"); texts.Add(Body());
            Press("NextButton"); texts.Add(Body());
            FindAll<CheckBox>(w).First(c => (c.Content as string) == "Afficher le microphone dans le mélangeur").IsChecked = true;
            Press("NextButton"); texts.Add(Body());
            var last = ((Button)w.FindName("NextButton")).Content;
            Press("BackButton");
            return (texts, last, w.Step, w.Choices, w.Finished);
        });
        Assert.Equal("Sonic Screwdriver — Configuration", r.texts[0]);
        Assert.Contains("Langue", r.texts[1]);
        Assert.Contains("Raccourcis", r.texts[2]);
        Assert.Contains("Relais du microphone", r.texts[3]); // no cable installed
        Assert.Contains("Tout est prêt", r.texts[4]);
        Assert.Equal("Terminer", r.last);
        Assert.Equal(2, r.Step);
        Assert.True(r.Choices.MicrophoneInMixer);
        Assert.False(r.Finished);
    }

    [Fact]
    public void Setup_wizard_hides_the_relay_line_when_a_cable_is_installed()
    {
        var shown = OnSta(() =>
        {
            EnsureApp();
            var w = new FirstRunWindow(AppSettings.CreateDefault(), cableInstalled: true);
            var click = new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent);
            ((Button)w.FindName("NextButton")).RaiseEvent(click);
            ((Button)w.FindName("NextButton")).RaiseEvent(click);
            return FindAll<TextBlock>(w).Any(t => t.Text.StartsWith("Microphone relay"));
        });
        Assert.False(shown);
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

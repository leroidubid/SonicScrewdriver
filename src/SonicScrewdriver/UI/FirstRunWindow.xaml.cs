using System.Windows;
using System.Windows.Controls;
using SonicScrewdriver.Localization;
using SonicScrewdriver.Settings;

namespace SonicScrewdriver.UI;

/// <summary>
/// The first-run wizard: four short screens (language, shortcuts, optional features, done). It only collects
/// <see cref="Choices"/>; the owner writes them with <see cref="FirstRunWizard.Apply"/> when <see cref="Finished"/> is true.
/// </summary>
public partial class FirstRunWindow : Window
{
    private const int Steps = 4;
    private readonly bool _cableInstalled;
    private readonly string _startLanguage;
    private bool _languageChanged;
    private int _step;
    private string _language;
    private bool _shortcuts, _microphone, _notify, _updates;

    /// <summary>True when the user went through to Finish; false for Skip or closing the window.</summary>
    public bool Finished { get; private set; }

    public FirstRunWindow(AppSettings current, bool cableInstalled)
    {
        InitializeComponent();
        _cableInstalled = cableInstalled;
        var start = FirstRunWizard.ChoicesFrom(current);
        _startLanguage = current.Language;
        (_language, _shortcuts, _microphone, _notify, _updates) = (start.Language, start.Shortcuts, start.MicrophoneInMixer, start.NotifyDeviceChanges, start.CheckUpdates);
        Closed += (_, _) => { if (_languageChanged) Loc.Init(_startLanguage); }; // the rest of the app keeps its language until the next start
        Render();
    }

    public WizardChoices Choices => new(_language, _shortcuts, _microphone, _notify, _updates);

    /// <summary>The step shown, from 0 (tests).</summary>
    public int Step => _step;

    private void Render()
    {
        Title = Loc.T("Sonic Screwdriver — Setup");
        StepText.Text = Loc.F("Step {0} of {1}", _step + 1, Steps);
        BackButton.Content = Loc.T("Back");
        BackButton.Visibility = _step == 0 ? Visibility.Hidden : Visibility.Visible;
        NextButton.Content = _step == Steps - 1 ? Loc.T("Finish") : Loc.T("Next");
        SkipButton.Content = Loc.T("Skip setup");
        SkipButton.Visibility = _step == Steps - 1 ? Visibility.Hidden : Visibility.Visible;
        Body.Children.Clear();
        switch (_step)
        {
            case 0: BuildLanguage(); break;
            case 1: BuildShortcuts(); break;
            case 2: BuildFeatures(); break;
            default: BuildDone(); break;
        }
    }

    private TextBlock Line(string text, bool subtle = false, double top = 0) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        Foreground = (System.Windows.Media.Brush)FindResource(subtle ? "SubtleBrush" : "FgBrush"),
        FontSize = subtle ? 12 : 13,
        Margin = new Thickness(0, top, 0, 0),
    };

    private void BuildLanguage()
    {
        TitleText.Text = Loc.T("Language");
        Body.Children.Add(Line(Loc.T("Pick the language of the menus and windows. The whole app uses it from the next start.")));
        var box = new ComboBox { Width = 260, Height = 32, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 14, 0, 0), SelectedValuePath = "Id" };
        var template = new DataTemplate();
        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(SettingsWindow.LanguageChoice.Label)));
        template.VisualTree = text;
        box.ItemTemplate = template;
        box.ItemsSource = new[]
        {
            new SettingsWindow.LanguageChoice("auto", Loc.T("Automatic (Windows language)")),
            new SettingsWindow.LanguageChoice("en", "English"),
            new SettingsWindow.LanguageChoice("fr", "Français"),
        };
        box.SelectedValue = _language;
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedValue is not string chosen || chosen == _language) return;
            _language = chosen;
            _languageChanged = true;
            Loc.Init(chosen); // the wizard follows at once
            Dispatcher.BeginInvoke(Render);
        };
        Body.Children.Add(box);
    }

    private void BuildShortcuts()
    {
        TitleText.Text = Loc.T("Shortcuts");
        Body.Children.Add(Line(Loc.T("Change the volume of the app you are using without opening anything.")));
        var fg = (System.Windows.Media.Brush)FindResource("FgBrush");
        var on = new RadioButton { Content = Loc.T("Ctrl + media keys, on the app in use"), GroupName = "shortcuts", IsChecked = _shortcuts, Foreground = fg, Margin = new Thickness(0, 14, 0, 0) };
        var off = new RadioButton { Content = Loc.T("None for now"), GroupName = "shortcuts", IsChecked = !_shortcuts, Foreground = fg, Margin = new Thickness(0, 8, 0, 0) };
        on.Checked += (_, _) => _shortcuts = true;
        off.Checked += (_, _) => _shortcuts = false;
        Body.Children.Add(on);
        Body.Children.Add(off);
        Body.Children.Add(Line(Loc.T("The icon is in the tray, next to the clock: click it to open the mixer."), subtle: true, top: 16));
    }

    private void AddSwitch(string label, string purpose, bool isOn, Action<bool> set, double top)
    {
        var box = new CheckBox { Content = label, IsChecked = isOn, Style = (Style)FindResource("SwitchToggle"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, top, 0, 0) };
        box.Checked += (_, _) => set(true);
        box.Unchecked += (_, _) => set(false);
        Body.Children.Add(box);
        Body.Children.Add(Line(purpose, subtle: true, top: 2));
    }

    private void BuildFeatures()
    {
        TitleText.Text = Loc.T("Optional features");
        Body.Children.Add(Line(Loc.T("Each one can be changed later in Settings.")));
        AddSwitch(Loc.T("Show the microphone in the mixer"), Loc.T("Adjust or mute your microphone next to your apps."), _microphone, v => _microphone = v, 12);
        AddSwitch(Loc.T("Notify when a device changes"), Loc.T("Get a message when headphones or a microphone are plugged in or removed."), _notify, v => _notify = v, 10);
        AddSwitch(Loc.T("Check for updates"), Loc.T("Hear about new versions. Off by default: nothing is sent over the network unless you turn it on."), _updates, v => _updates = v, 10);
        if (!_cableInstalled)
            Body.Children.Add(Line(Loc.T("Microphone relay: needs a virtual cable (VB-Cable or Voicemeeter), see Settings > Microphone"), subtle: true, top: 14));
    }

    private void BuildDone()
    {
        TitleText.Text = Loc.T("All set");
        Body.Children.Add(Line(Loc.T("Sonic Screwdriver lives in the tray: right-click the icon for the menu and the settings.")));
        Body.Children.Add(Line(Loc.T("You can run this setup again from Settings > General."), subtle: true, top: 12));
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (_step > 0) { _step--; Render(); }
    }

    private void Next_Click(object sender, RoutedEventArgs e)
    {
        if (_step < Steps - 1) { _step++; Render(); return; }
        Finished = true;
        Close();
    }

    private void Skip_Click(object sender, RoutedEventArgs e) => Close();
}

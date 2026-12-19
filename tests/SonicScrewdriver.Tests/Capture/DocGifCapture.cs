using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SonicScrewdriver.Audio;
using SonicScrewdriver.Localization;
using SonicScrewdriver.Settings;
using SonicScrewdriver.Tests.Actions;
using SonicScrewdriver.UI;

namespace SonicScrewdriver.Tests.Capture;

/// <summary>
/// Skipped unless SS_CAPTURE_DIR is set. Builds the real settings window and flyout in-process with sample data, scripts the
/// interactions and writes the frames (PNG) plus manifest.json to that folder. tools/make-gifs.ps1 runs it, then tools/assemble_gifs.py
/// turns the frames into GIFs. Only generic sample names are shown (Speakers, Headset, CABLE Output, Discord, Steam).
/// </summary>
public sealed class CaptureFactAttribute : FactAttribute
{
    public CaptureFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SS_CAPTURE_DIR")))
            Skip = "Doc GIF capture: set SS_CAPTURE_DIR (see tools/make-gifs.ps1).";
    }
}

public class DocGifCapture
{
    private sealed record Choice(string Id, string Label);

    private sealed class Recorder
    {
        public readonly string Dir;
        public readonly string Name;
        public readonly List<(string File, int Ms)> Frames = new();
        public Recorder(string dir, string name) { Dir = dir; Name = name; }
    }

    private static readonly Brush Highlight = new SolidColorBrush(Color.FromRgb(0xFF, 0xC1, 0x07));

    private static void OnSta(Action work)
    {
        Exception? error = null;
        var thread = new Thread(() => { try { work(); } catch (Exception ex) { error = ex; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) throw new InvalidOperationException(error.Message, error);
    }

    private static void EnsureApp()
    {
        if (Application.Current is not null) return;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/SonicScrewdriver;component/UI/Theme.xaml") });        SonicScrewdriver.UI.ThemeManager.Apply("dark");
    }

    private static void Flush(Window w)
    {
        for (var i = 0; i < 3; i++)
        {
            w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, () => { });
            w.UpdateLayout();
        }
    }

    private static IEnumerable<T> FindAll<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T self) yield return self;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var d in FindAll<T>(child)) yield return d;
    }

    private static FakeAudio SampleAudio()
    {
        var audio = new FakeAudio();
        audio.Apps["discord.exe"] = (0.7f, false);
        audio.Apps["spotify.exe"] = (0.45f, false);
        audio.Apps["steam.exe"] = (0.9f, false);
        audio.Apps["firefox.exe"] = (0.6f, false);
        audio.DeviceList = new List<AudioDevice>
        {
            new("spk", "Speakers", true, 0.55f, false, audio.GetApps()),
            new("hs", "Headset", false, 0.8f, false, new List<AudioApp>()),
        };
        return audio;
    }

    private static AppSettings SampleSettings()
    {
        var s = AppSettings.CreateDefault();
        s.CollapsedCards = null; // every card folded, as on a first launch
        s.ShowAdvancedSettings = true; // the guides show the advanced cards too
        return s;
    }

    // ---- frame capture ----

    /// <summary>Renders the window (with a drawn title bar) and, when given, a pointer and a highlight frame around <paramref name="target"/>.</summary>
    private static void Snap(Recorder rec, Window w, int ms, FrameworkElement? target = null, bool pointer = true, bool chrome = true)
    {
        Flush(w);
        var bar = chrome ? 32 : 0;
        var content = Client(w); // the client area: the real title bar and borders are drawn below
        var width = (int)Math.Ceiling(content.ActualWidth);
        var height = (int)Math.Ceiling(content.ActualHeight);
        var body = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        body.Render(content);

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(w is SettingsWindow ? new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x1A)) : new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20)), null, new Rect(0, 0, width, bar + height));
            if (chrome) DrawTitleBar(dc, w, width, bar);
            dc.DrawImage(body, new Rect(0, bar, width, height));
            if (target is not null && target.IsVisible)
            {
                var box = target.TransformToAncestor(content).TransformBounds(new Rect(0, 0, target.ActualWidth, target.ActualHeight));
                box.Offset(0, bar);
                box.Inflate(4, 3);
                dc.DrawRoundedRectangle(null, new Pen(Highlight, 2.5), box, 6, 6);
                if (pointer)
                {
                    var tip = new Point(Math.Min(box.Left + box.Width / 2, box.Left + 60), box.Top + box.Height * 0.7);
                    var arrow = Geometry.Parse("M0,0 L0,17 L4.2,13 L7,19.5 L9.6,18.4 L6.8,12 L12,12 Z");
                    dc.PushTransform(new TranslateTransform(tip.X, tip.Y));
                    dc.PushTransform(new ScaleTransform(1.25, 1.25));
                    dc.DrawGeometry(Brushes.White, new Pen(Brushes.Black, 1.2), arrow);
                    dc.Pop();
                    dc.Pop();
                }
            }
        }
        var frame = new RenderTargetBitmap(width, bar + height, 96, 96, PixelFormats.Pbgra32);
        frame.Render(visual);
        var file = $"{rec.Name}_{rec.Frames.Count + 1:00}.png";
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(frame));
        using (var fs = File.Create(Path.Combine(rec.Dir, file))) encoder.Save(fs);
        rec.Frames.Add((file, ms));
    }

    /// <summary>The element that holds the window content, margins included (the window background is painted behind it).</summary>
    private static FrameworkElement Client(Window w) => (FrameworkElement)VisualTreeHelper.GetParent((DependencyObject)w.Content);

    private static void DrawTitleBar(DrawingContext dc, Window w, int width, int bar)
    {
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x2E, 0x2E, 0x30)), null, new Rect(0, 0, width, bar));
            var icon = new FormattedText("\uE9E9", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe MDL2 Assets"), 14, Brushes.White, 1.0);
            dc.DrawText(icon, new Point(10, (bar - icon.Height) / 2));
            var title = new FormattedText(w.Title, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, Brushes.White, 1.0);
            dc.DrawText(title, new Point(34, (bar - title.Height) / 2));
            foreach (var (glyph, x) in new[] { ("\uE921", width - 138.0), ("\uE922", width - 92.0), ("\uE8BB", width - 46.0) })
            {
                var g = new FormattedText(glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe MDL2 Assets"), 10, Brushes.White, 1.0);
                dc.DrawText(g, new Point(x + 18, (bar - g.Height) / 2));
            }
    }

    // ---- interactions ----

    private static void ClickTitle(Window w, string englishTitle)
    {
        var title = FindAll<TextBlock>(w).First(t => t.Text == Loc.T(englishTitle) && t.Style == (Style)w.FindResource("CardTitle"));
        var click = (Border)((StackPanel)title.Parent).Parent;
        click.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
    }

    private static FrameworkElement TitleOf(Window w, string englishTitle) =>
        FindAll<TextBlock>(w).First(t => t.Text == Loc.T(englishTitle) && t.Style == (Style)w.FindResource("CardTitle"));

    /// <summary>The switch shown in the header of a card (the proxy of the hidden original).</summary>
    private static CheckBox HeaderSwitch(Window w, string englishTitle)
    {
        var header = (StackPanel)((Border)((StackPanel)TitleOf(w, englishTitle).Parent).Parent).Parent;
        return header.Children.OfType<CheckBox>().First();
    }

    private static void Tab(Window w, int index) => ((TabControl)w.FindName("Tabs")).SelectedIndex = index;

    /// <summary>Opens the settings window off screen with a client area of 640 x <paramref name="height"/>.</summary>
    private static Window OpenSettings(AppSettings settings, FakeAudio audio, int height)
    {
        var w = new SettingsWindow(settings, audio)
        {
            Width = 700, Height = height + 60, MinWidth = 0, MinHeight = 0,
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = 0,
            ShowActivated = false, ShowInTaskbar = false,
        };
        w.Show();
        Flush(w);
        var client = Client(w);
        w.Width += 640 - client.ActualWidth;
        w.Height += height - client.ActualHeight;
        Flush(w);
        return w;
    }

    private static void Replace(ComboBox box, IEnumerable<Choice> choices, string? selectedId)
    {
        box.ItemsSource = choices.ToList();
        box.SelectedValue = selectedId;
    }

    // ---- the scripts ----

    private static void SearchGif(Recorder rec)
    {
        var w = OpenSettings(SampleSettings(), SampleAudio(), 560);
        var win = (SettingsWindow)w;
        var box = (FrameworkElement)w.FindName("SearchBox");
        Tab(w, 1);
        Snap(rec, w, 1100);
        win.SearchText = "mi";
        Snap(rec, w, 700, box);
        win.SearchText = "micro";
        Snap(rec, w, 1300, box);
        var micTab = ((TabControl)w.FindName("Tabs")).Items.OfType<TabItem>().ElementAt(2);
        Tab(w, 2);
        Snap(rec, w, 1500, micTab, pointer: true);
        win.SearchText = "";
        Snap(rec, w, 1000, FindAll<Button>(w).First(b => b.Name == "SearchClearButton"), pointer: false);
        w.Close();
    }

    private static void FoldGif(Recorder rec)
    {
        var w = OpenSettings(SampleSettings(), SampleAudio(), 520);
        Tab(w, 1);
        Snap(rec, w, 1000);
        var sw = HeaderSwitch(w, "Automatic ducking");
        Snap(rec, w, 700, sw);
        sw.IsChecked = true;
        Snap(rec, w, 1000, sw);
        ClickTitle(w, "Automatic ducking");
        Snap(rec, w, 1300, TitleOf(w, "Automatic ducking"));
        ClickTitle(w, "Automatic ducking");
        Snap(rec, w, 1000, TitleOf(w, "Automatic ducking"));
        w.Close();
    }

    private static void QuietGif(Recorder rec)
    {
        var w = OpenSettings(SampleSettings(), SampleAudio(), 520);
        Tab(w, 1);
        Snap(rec, w, 900);
        ClickTitle(w, "Quiet hours");
        Snap(rec, w, 900, TitleOf(w, "Quiet hours"));
        var sw = HeaderSwitch(w, "Quiet hours");
        sw.IsChecked = true;
        Snap(rec, w, 1000, sw);
        var add = FindAll<Button>(w).First(b => (b.Content as string) == Loc.T("+ Add hours"));
        Snap(rec, w, 700, add);
        add.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Snap(rec, w, 900);
        var panel = (StackPanel)w.FindName("QuietPanel");
        var cap = FindAll<TextBox>(panel).Last();
        cap.Text = "25";
        Snap(rec, w, 1500, cap);
        w.Close();
    }

    private static void RelayGif(Recorder rec)
    {
        var w = OpenSettings(SampleSettings(), SampleAudio(), 690);
        var mics = new[] { new Choice("m1", "Headset Microphone"), new Choice("m2", "Webcam Microphone") };
        var cableIn = new[] { new Choice("spk", "Speakers"), new Choice("c1", "CABLE Input (VB-Audio Virtual Cable)") };
        var cableOut = new[] { new Choice("", Loc.T("Don't change the Windows default")), new Choice("c2", "CABLE Output (VB-Audio Virtual Cable)") };
        var sourceBox = (ComboBox)w.FindName("MicGateSourceBox");
        var deviceBox = (ComboBox)w.FindName("MicGateDeviceBox");
        var outBox = (ComboBox)w.FindName("MicGateCableOutBox");
        Replace(sourceBox, mics, null);
        Replace(deviceBox, cableIn, null);
        Replace(outBox, cableOut, "");
        var relayOn = (CheckBox)w.FindName("MicRelayOnBox");
        relayOn.IsEnabled = true; // the real window greys it out when no virtual cable is installed on the machine
        var noCable = (FrameworkElement)w.FindName("MicRelayNoCable");
        noCable.Visibility = Visibility.Visible; // step 2 shows the hint of a machine without a cable; it goes away once one is installed
        Tab(w, 2);
        Snap(rec, w, 1000);
        ClickTitle(w, "Microphone relay");
        var sw = HeaderSwitch(w, "Microphone relay");
        Snap(rec, w, 1600, TitleOf(w, "Microphone relay"));
        noCable.Visibility = Visibility.Collapsed;
        sw.IsChecked = true;
        Snap(rec, w, 1200, sw);
        var gate = (KeyCaptureBox)w.FindName("MicGateBox");
        gate.Value = "Ctrl+Alt+M";
        Snap(rec, w, 1100, gate);
        sourceBox.SelectedValue = "m1";
        Snap(rec, w, 1100, sourceBox);
        deviceBox.SelectedValue = "c1";
        Snap(rec, w, 1100, deviceBox);
        var target = (ComboBox)w.FindName("MicGateTargetBox");
        target.Text = "discord.exe";
        Snap(rec, w, 1100, target);
        outBox.SelectedValue = "c2";
        Snap(rec, w, 1600, outBox);
        w.Close();
    }

    private sealed class SampleMic : IMicrophone
    {
        public bool Available => true;
        public string Name => "Headset Microphone";
        public float Volume { get; set; } = 0.65f;
        public bool Muted { get; set; }
    }

    private static void FlyoutGif(Recorder rec)
    {
        var audio = SampleAudio();
        var settings = SampleSettings();
        var fly = new FlyoutWindow(audio, () => settings, () => { }, new FakeMedia(), () => new SampleMic())
        {
            Left = -20000, Top = 0, ShowActivated = false, ShowInTaskbar = false, Topmost = false,
        };
        typeof(FlyoutWindow).GetMethod("Refresh", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(fly, null);
        fly.Show();
        Flush(fly);
        // The "other microphones" link would list the real devices of this machine: never shown.
        if (fly.FindName("OtherMicsToggle") is FrameworkElement other) other.Visibility = Visibility.Collapsed;
        Snap(rec, fly, 1800, chrome: false);
        var toggle = (Button)fly.FindName("OtherOutputsToggle");
        Snap(rec, fly, 900, toggle, chrome: false);
        toggle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Snap(rec, fly, 2200, chrome: false);
        fly.Close();
    }

    [CaptureFact]
    public void Capture_all()
    {
        var root = Environment.GetEnvironmentVariable("SS_CAPTURE_DIR")!;
        Directory.CreateDirectory(root);
        var manifest = new StringBuilder("[\n");
        var first = true;
        OnSta(() =>
        {
            EnsureApp();
            foreach (var lang in new[] { "en" })
            {
                using var _ = Loc.Use(lang);
                var scripts = new (string Name, Action<Recorder> Run)[]
                {
                    ("search", SearchGif), ("fold", FoldGif), ("quiet-hours", QuietGif), ("mic-relay", RelayGif), ("flyout", FlyoutGif),
                };
                foreach (var (name, run) in scripts)
                {
                    var rec = new Recorder(root, name + (lang == "en" ? "" : "-" + lang));
                    run(rec);
                    if (!first) manifest.Append(",\n");
                    first = false;
                    manifest.Append($"  {{\"name\": \"{rec.Name}\", \"frames\": [{string.Join(", ", rec.Frames.Select(f => $"[\"{f.File}\", {f.Ms}]"))}]}}");
                }
            }
        });
        manifest.Append("\n]\n");
        File.WriteAllText(Path.Combine(root, "manifest.json"), manifest.ToString());
    }
}

using System.Windows;
using System.Windows.Controls;
using SonicScrewdriver.Audio;
using SonicScrewdriver.Settings;
using SonicScrewdriver.Localization;

namespace SonicScrewdriver.UI;

/// <summary>The cards added after the first release (mute everything, profiles, limits, routing, ...): their controls and their read-back.</summary>
public partial class SettingsWindow
{
    /// <summary>Single-chord boxes other than the competitive one: a chord is unique across all of them and the free shortcuts.</summary>
    private readonly List<KeyCaptureBox> _chordBoxes = new();
    /// <summary>Parts of cards outside the Shortcuts section that depend on shortcuts or observers: greyed out in competitive mode.</summary>
    private readonly List<FrameworkElement> _shortcutOnly = new();

    private readonly Dictionary<string, KeyCaptureBox> _toggleBoxes = new();

    /// <summary>One row per switchable option: its name, a chord box (modifier plus a key or a mouse button) and Clear.</summary>
    private void InitToggleShortcuts(AppSettings current)
    {
        foreach (var toggle in OptionToggles.All)
        {
            var box = new KeyCaptureBox { Chord = true, Width = 220, Height = 32, Style = (Style)FindResource(typeof(TextBox)) };
            if (current.ToggleHotkeys.TryGetValue(toggle.Id, out var chord)) box.Value = chord;
            SetupChordBox(box, ToggleShortcutError);
            _toggleBoxes[toggle.Id] = box;
            var clear = new Button { Content = "Clear", Style = (Style)FindResource("FlatButton"), Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(8, 0, 0, 0) };
            clear.Click += (_, _) => { box.Value = null; ToggleShortcutError.Text = ""; };
            var label = new TextBlock { Text = toggle.Label, Width = 190, VerticalAlignment = VerticalAlignment.Center, Foreground = (System.Windows.Media.Brush)FindResource("SubtleBrush") };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            row.Children.Add(label);
            row.Children.Add(box);
            row.Children.Add(clear);
            ToggleShortcutPanel.Children.Add(row);
        }
    }

    private Dictionary<string, string> ReadToggleShortcuts() =>
        _toggleBoxes.Where(p => p.Value.Value is { Length: > 0 }).ToDictionary(p => p.Key, p => p.Value.Value!);

    private void InitExtras(AppSettings current, IAudioSessionService audio)
    {
        _audioService = audio;
        InitToggleShortcuts(current);
        _deviceChoices = audio.GetDevices().Select(d => new DeviceChoice(d.Id, d.Name)).ToList();
        MuteAllBox.Value = current.MuteAllHotkey;
        SetupChordBox(MuteAllBox, MuteAllError);
        MicBox.Value = current.MicMuteHotkey;
        MicMixerBox.IsChecked = current.MicrophoneInMixer;
        SetupChordBox(MicBox, MicError);
        MicGateBox.Value = current.MicGateHotkey;
        SetupChordBox(MicGateBox, MicGateError);
        MicGateTargetBox.ItemsSource = AutoChoices;
        MicGateTargetBox.Text = current.MicGateTargetExe;
        FillRelayChoices(current);
        MicGateHoldBox.IsChecked = current.MicGateHold;
        var hasCable = Audio.VirtualCables.IsInstalled();
        MicRelayOnBox.IsChecked = hasCable && current.MicRelayEnabled == true;
        MicRelayOnBox.IsEnabled = hasCable;
        MicRelayNoCable.Visibility = hasCable ? Visibility.Collapsed : Visibility.Visible;
        var hasSeveral = Audio.VirtualCables.HasSeveralCables();
        MicGateSwapBox.IsChecked = hasSeveral && current.MicGateSwap;
        MicGateSwapBox.IsEnabled = hasSeveral;
        MicGateSwapNeeds.Visibility = hasSeveral ? Visibility.Collapsed : Visibility.Visible;
        VoicemeeterPanel.Visibility = Audio.VoicemeeterRemote.IsInstalled() ? Visibility.Visible : Visibility.Collapsed;
        RefreshVoicemeeterRunning();
        var vmTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        vmTimer.Tick += (_, _) => RefreshVoicemeeterRunning();
        vmTimer.Start();
        Closed += (_, _) => vmTimer.Stop();
        foreach (var l in current.MaxVolumes) AddLimitRow(l);
        QuietHoursBox.IsChecked = current.QuietHoursEnabled;
        QuietLightBox.IsChecked = current.QuietFollowNightLight;
        QuietLightCapBox.Text = current.QuietNightLightCap.ToString();
        foreach (var w in current.QuietHours) AddQuietRow(w);
        InitProfiles(current);
        InitDucking(current);
        InitStreamer(current);
        InitLeveling(current);
        InitAppMic(current);
        InitPriority(current);
        InitRouting(current);
        NowPlayingBox.IsChecked = current.NowPlayingInMixer;
        _shortcutOnly.Add(NowPlayingBox);
        _shortcutOnly.Add(NowPlayingHint);
        ApplyCompetitiveState();
    }

    private static List<DeviceChoice> RelayChoices(IEnumerable<DeviceChoice> all, bool capture, params string[] keepIds) =>
        Audio.RelayDevices.Filter(all.Select(c => (c.Id, c.Label)), capture, n => Loc.F("Voicemeeter cable {0}", n), new HashSet<string>(keepIds.Where(k => k.Length > 0)))
            .Select(d => new DeviceChoice(d.Id, d.Name)).ToList();

    /// <summary>
    /// Fills the relay pickers from the devices plugged in now. Voicemeeter's many endpoints are reduced to its two cables here only
    /// (the mixer's own lists are untouched); a saved device that is gone stays listed as "not plugged in".
    /// </summary>
    private void FillRelayChoices(AppSettings current)
    {
        var render = _audioService.GetDevices().Select(d => new DeviceChoice(d.Id, d.Name)).ToList();
        var capture = Audio.CaptureDevices.List().Select(d => new DeviceChoice(d.Id, d.Name)).ToList();
        var gateChoices = RelayChoices(render, false, current.MicGateDeviceId);
        if (current.MicGateDeviceId.Length > 0 && gateChoices.All(c => c.Id != current.MicGateDeviceId))
            gateChoices.Add(new DeviceChoice(current.MicGateDeviceId, (current.MicGateDeviceName.Length > 0 ? current.MicGateDeviceName : current.MicGateDeviceId) + Loc.T(" (not plugged in)")));
        var micChoices = RelayChoices(capture, true, current.MicGateSourceId, current.MicGateTargetMicId, current.MicGateCableOutId);
        if (current.MicGateSourceId.Length > 0 && micChoices.All(c => c.Id != current.MicGateSourceId))
            micChoices.Add(new DeviceChoice(current.MicGateSourceId, (current.MicGateSourceName.Length > 0 ? current.MicGateSourceName : current.MicGateSourceId) + Loc.T(" (not plugged in)")));
        MicGateSourceBox.ItemTemplate = LabelTemplate();
        MicGateSourceBox.ItemsSource = micChoices;
        MicGateSourceBox.SelectedValue = current.MicGateSourceId.Length > 0 ? current.MicGateSourceId : null;
        MicGateDeviceBox.ItemTemplate = LabelTemplate();
        MicGateDeviceBox.ItemsSource = gateChoices;
        MicGateDeviceBox.SelectedValue = current.MicGateDeviceId.Length > 0 ? current.MicGateDeviceId : null;
        var cableChoices = RelayChoices(render, false, current.MicGateTargetCableId);
        if (current.MicGateTargetCableId.Length > 0 && cableChoices.All(c => c.Id != current.MicGateTargetCableId))
            cableChoices.Add(new DeviceChoice(current.MicGateTargetCableId, (current.MicGateTargetCableName.Length > 0 ? current.MicGateTargetCableName : current.MicGateTargetCableId) + Loc.T(" (not plugged in)")));
        var cableMics = micChoices.ToList();
        if (current.MicGateTargetMicId.Length > 0 && cableMics.All(c => c.Id != current.MicGateTargetMicId))
            cableMics.Add(new DeviceChoice(current.MicGateTargetMicId, (current.MicGateTargetMicName.Length > 0 ? current.MicGateTargetMicName : current.MicGateTargetMicId) + Loc.T(" (not plugged in)")));
        MicGateTargetCableBox.ItemTemplate = LabelTemplate();
        MicGateTargetCableBox.ItemsSource = cableChoices;
        MicGateTargetCableBox.SelectedValue = current.MicGateTargetCableId.Length > 0 ? current.MicGateTargetCableId : null;
        MicGateTargetMicBox.ItemTemplate = LabelTemplate();
        MicGateTargetMicBox.ItemsSource = cableMics;
        MicGateTargetMicBox.SelectedValue = current.MicGateTargetMicId.Length > 0 ? current.MicGateTargetMicId : null;
        var cableOuts = new List<DeviceChoice> { new("", Loc.T("Don't change the Windows default")) };
        cableOuts.AddRange(micChoices);
        if (current.MicGateCableOutId.Length > 0 && cableOuts.All(c => c.Id != current.MicGateCableOutId))
            cableOuts.Add(new DeviceChoice(current.MicGateCableOutId, (current.MicGateCableOutName.Length > 0 ? current.MicGateCableOutName : current.MicGateCableOutId) + Loc.T(" (not plugged in)")));
        MicGateCableOutBox.ItemTemplate = LabelTemplate();
        MicGateCableOutBox.ItemsSource = cableOuts;
        MicGateCableOutBox.SelectedValue = current.MicGateCableOutId;
    }

    /// <summary>The relay pickers' selection into the settings.</summary>
    private void ReadRelayChoices(AppSettings s)
    {
        var gate = MicGateDeviceBox.SelectedItem as DeviceChoice;
        s.MicGateDeviceId = gate?.Id ?? "";
        s.MicGateDeviceName = (gate?.Label ?? "").Replace(Loc.T(" (not plugged in)"), "");
        var source = MicGateSourceBox.SelectedItem as DeviceChoice;
        s.MicGateSourceId = source?.Id ?? "";
        s.MicGateSourceName = (source?.Label ?? "").Replace(Loc.T(" (not plugged in)"), "");
        var cableOut = MicGateCableOutBox.SelectedItem as DeviceChoice;
        s.MicGateCableOutId = cableOut?.Id ?? "";
        s.MicGateCableOutName = s.MicGateCableOutId.Length > 0 ? (cableOut?.Label ?? "").Replace(Loc.T(" (not plugged in)"), "") : "";
        var cable = MicGateTargetCableBox.SelectedItem as DeviceChoice;
        s.MicGateTargetCableId = cable?.Id ?? "";
        s.MicGateTargetCableName = (cable?.Label ?? "").Replace(Loc.T(" (not plugged in)"), "");
        var cableMic = MicGateTargetMicBox.SelectedItem as DeviceChoice;
        s.MicGateTargetMicId = cableMic?.Id ?? "";
        s.MicGateTargetMicName = (cableMic?.Label ?? "").Replace(Loc.T(" (not plugged in)"), "");
    }

    private void ReadExtras(AppSettings s)
    {
        s.MuteAllHotkey = MuteAllBox.Value;
        s.MicMuteHotkey = MicBox.Value;
        s.MicGateHotkey = MicGateBox.Value;
        s.ToggleHotkeys = ReadToggleShortcuts();
        ReadRelayChoices(s);
        s.MicGateTargetExe = BindingRowViewModel.ExeFromLabel(MicGateTargetBox.Text ?? "");
        s.MicGateHold = MicGateHoldBox.IsChecked == true;
        s.MicRelayEnabled = MicRelayOnBox.IsChecked == true;
        s.MicGateSwap = MicGateSwapBox.IsChecked == true;
        s.MicrophoneInMixer = MicMixerBox.IsChecked == true;
        s.Profiles = ReadProfiles();
        s.Ducking = ReadDucking();
        s.Streamer = ReadStreamer();
        s.Leveling = ReadLeveling();
        ReadAppMic(s);
        ReadPriority(s);
        s.RoutingRules = ReadRouting();
        s.NowPlayingInMixer = NowPlayingBox.IsChecked == true;
        s.QuietHoursEnabled = QuietHoursBox.IsChecked == true;
        s.QuietFollowNightLight = QuietLightBox.IsChecked == true;
        s.QuietNightLightCap = int.TryParse(QuietLightCapBox.Text, out var lc) ? lc : 0;
        s.QuietHours = _quietRows.Select(r => new QuietWindow(r.Start.Text.Trim(), r.End.Text.Trim(), int.TryParse(r.Cap.Text, out var c) ? c : 0)).ToList();
        s.MaxVolumes = _limitRows.Select(r => new AppLimit(BindingRowViewModel.ExeFromLabel(r.Exe.Text ?? ""), int.TryParse(r.Percent.Text, out var p) ? p : 0)).ToList();
    }

    private sealed record QuietRow(TextBox Start, TextBox End, TextBox Cap);
    private readonly List<QuietRow> _quietRows = new();

    private void AddQuiet_Click(object sender, RoutedEventArgs e) => AddQuietRow(null);

    private void AddQuietRow(QuietWindow? window)
    {
        TextBox Box(string text, int width, string tip) => new() { Width = width, Height = 32, HorizontalContentAlignment = HorizontalAlignment.Center, Text = text, ToolTip = tip, Margin = new Thickness(6, 0, 0, 0) };
        TextBlock Label(string text) => new() { Text = text, Foreground = (System.Windows.Media.Brush)FindResource("SubtleBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        var start = Box(window?.Start ?? "23:00", 56, Loc.T("Start time, e.g. 23:00"));
        var end = Box(window?.End ?? "07:00", 56, Loc.T("End time, e.g. 07:00"));
        var cap = Box((window?.CapPercent ?? 30).ToString(), 48, Loc.T("Maximum master volume (1-100 %)"));
        start.HorizontalAlignment = HorizontalAlignment.Left;
        start.Margin = new Thickness(0);
        var row = new QuietRow(start, end, cap);
        RemovableRow(QuietPanel, () => _quietRows.Remove(row), start, Label(Loc.T("to")), end, Label(Loc.T("max")), cap, Label("%"));
        _quietRows.Add(row);
    }

    /// <summary>
    /// "Set up Voicemeeter": starts it when needed, routes its two virtual inputs to B1 / B2 only (see <see cref="Audio.VoicemeeterSetup"/>),
    /// then sets the four cable pickers to Voicemeeter's cables, replacing any earlier choice. The real microphone is kept when already chosen.
    /// </summary>
    private async void VoicemeeterSetup_Click(object sender, RoutedEventArgs e)
    {
        VoicemeeterSetupBtn.IsEnabled = false;
        VoicemeeterStatus.Text = "";
        try
        {
            var report = await Task.Run(() =>
            {
                var folder = Audio.VoicemeeterRemote.FindFolder();
                using var remote = Audio.VoicemeeterRemote.TryLoad();
                if (folder is null || remote is null) return new Audio.VoicemeeterReport(Audio.SetupStatus.NotInstalled, 0, Array.Empty<Audio.ParamChange>());
                return Audio.VoicemeeterSetup.Apply(remote, Audio.VoicemeeterSetup.PreferredRunType(folder), Thread.Sleep);
            });
            VoicemeeterStatus.Text = report.Status switch
            {
                Audio.SetupStatus.Ready => Loc.T("Voicemeeter ready"),
                Audio.SetupStatus.NotInstalled => Loc.T("Voicemeeter is not installed"),
                Audio.SetupStatus.StandardOnly => Loc.T("Voicemeeter Standard has one cable only: use Banana or Potato"),
                Audio.SetupStatus.CouldNotStart => Loc.T("Could not start Voicemeeter"),
                _ => Loc.T("Voicemeeter did not accept the settings"),
            };
            if (report.Status != Audio.SetupStatus.Ready) return;
            var snapshot = new AppSettings();
            ReadRelayChoices(snapshot);
            // The button owns the four cable choices: it sets them again every time, so a wrong earlier choice (or none) is fixed in one click.
            snapshot.MicGateDeviceId = snapshot.MicGateCableOutId = snapshot.MicGateTargetCableId = snapshot.MicGateTargetMicId = "";
            snapshot.MicGateDeviceName = snapshot.MicGateCableOutName = snapshot.MicGateTargetCableName = snapshot.MicGateTargetMicName = "";
            AutoFillRelay(snapshot);
            FillRelayChoices(snapshot);
            var several = Audio.VirtualCables.HasSeveralCables();
            MicGateSwapBox.IsEnabled = several;
            MicGateSwapNeeds.Visibility = several ? Visibility.Collapsed : Visibility.Visible;
        }
        catch (Exception ex)
        {
            VoicemeeterStatus.Text = ex.Message;
        }
        finally { VoicemeeterSetupBtn.IsEnabled = true; }
    }

    /// <summary>Empty relay settings get Voicemeeter's cables; the real microphone defaults to the Windows one when it is not a virtual cable.</summary>
    private void AutoFillRelay(AppSettings s)
    {
        var render = _audioService.GetDevices().Select(d => (d.Id, d.Name)).ToList();
        var capture = Audio.CaptureDevices.List().Select(d => (d.Id, d.Name)).ToList();
        string Label(int cable) => Loc.F("Voicemeeter cable {0}", cable);
        if (s.MicGateDeviceId.Length == 0 && Audio.RelayDevices.FindCable(render, false, 1) is { } in1) { s.MicGateDeviceId = in1; s.MicGateDeviceName = Label(1); }
        if (s.MicGateCableOutId.Length == 0 && Audio.RelayDevices.FindCable(capture, true, 1) is { } out1) { s.MicGateCableOutId = out1; s.MicGateCableOutName = Label(1); }
        if (s.MicGateTargetCableId.Length == 0 && Audio.RelayDevices.FindCable(render, false, 2) is { } in2) { s.MicGateTargetCableId = in2; s.MicGateTargetCableName = Label(2); }
        if (s.MicGateTargetMicId.Length == 0 && Audio.RelayDevices.FindCable(capture, true, 2) is { } out2) { s.MicGateTargetMicId = out2; s.MicGateTargetMicName = Label(2); }
        if (s.MicGateSourceId.Length == 0)
        {
            var mic = Audio.CaptureDevices.DefaultReal();
            if (mic is not null) { s.MicGateSourceId = mic.Id; s.MicGateSourceName = mic.Name; }
        }
    }

    /// <summary>"Voicemeeter: running / not running" next to the setup button, refreshed every 3 s while the window is open.</summary>
    private void RefreshVoicemeeterRunning()
    {
        if (VoicemeeterPanel.Visibility != Visibility.Visible) return;
        VoicemeeterRunning.Text = Audio.VoicemeeterSetup.IsRunning() ? Loc.T("Voicemeeter is running") : Loc.T("Voicemeeter is not running: it starts with the relay");
    }

    private IEnumerable<string> ExtraErrors() => Enumerable.Empty<string>();

    private sealed record LimitRow(ComboBox Exe, TextBox Percent);
    private readonly List<LimitRow> _limitRows = new();

    private void AddLimit_Click(object sender, RoutedEventArgs e) => AddLimitRow(null);

    private void AddLimitRow(AppLimit? limit)
    {
        var exe = new ComboBox { IsEditable = true, Height = 32, ItemsSource = AutoChoices, Text = limit?.ExeName ?? "", ToolTip = Loc.T("Executable name, e.g. chrome.exe") };
        var percent = new TextBox { Width = 48, Height = 32, HorizontalContentAlignment = HorizontalAlignment.Center, Text = (limit?.Percent ?? 50).ToString(), ToolTip = Loc.T("Maximum volume (1-100 %)"), Margin = new Thickness(6, 0, 0, 0) };
        var row = new LimitRow(exe, percent);
        var border = RemovableRow(LimitPanel, () => _limitRows.Remove(row), exe, percent, new TextBlock { Text = "%", Foreground = (System.Windows.Media.Brush)FindResource("SubtleBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 10, 0) });
        _limitRows.Add(row);
    }

    /// <summary>A card row: the first part stretches, then the others, then a Remove button.</summary>
    private Border RemovableRow(Panel host, Action onRemove, params FrameworkElement[] parts)
    {
        var grid = new Grid();
        for (var i = 0; i <= parts.Length; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 0 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
        for (var i = 0; i < parts.Length; i++) { Grid.SetColumn(parts[i], i); grid.Children.Add(parts[i]); }
        var remove = new Button
        {
            Content = "", FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"), ToolTip = Loc.T("Remove"),
            Width = 32, Height = 32, Padding = new Thickness(0), Style = (Style)FindResource("FlatButton"),
        };
        Grid.SetColumn(remove, parts.Length);
        grid.Children.Add(remove);
        var border = new Border
        {
            Background = (System.Windows.Media.Brush)FindResource("RowBrush"), CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10), Margin = new Thickness(0, 0, 0, 8), Child = grid,
        };
        remove.Click += (_, _) => { host.Children.Remove(border); onRemove(); };
        host.Children.Add(border);
        return border;
    }

    /// <summary>A chord box that refuses chords used elsewhere in the window or taken by another program.</summary>
    private void SetupChordBox(KeyCaptureBox box, TextBlock error)
    {
        _chordBoxes.Add(box);
        box.Validator = chord =>
        {
            if (string.Equals(ModeHotkeyBox.Value, chord, StringComparison.OrdinalIgnoreCase))
                return Loc.F("{0} is the competitive mode shortcut. Choose another combination.", chord);
            if (_freeRows.Any(r => string.Equals(r.Box.Value, chord, StringComparison.OrdinalIgnoreCase)))
                return Loc.F("{0} is already used by a free shortcut. Choose another combination.", chord);
            if (_chordBoxes.Any(b => b != box && string.Equals(b.Value, chord, StringComparison.OrdinalIgnoreCase)))
                return Loc.F("{0} is already used by another shortcut. Choose another combination.", chord);
            if (Input.Hotkey.TryParse(chord, out var h, allowBare: true) && h.Modifiers != Input.Modifiers.None && _hotkeyAvailable?.Invoke(h) == false)
                return Loc.F("{0} is already used by Windows or another program. Choose another combination.", chord);
            return null;
        };
        box.Rejected += message => error.Text = message;
    }

    private void ClearMic_Click(object sender, RoutedEventArgs e)
    {
        MicBox.Value = null;
        MicError.Text = "";
    }

    private void ClearMicGate_Click(object sender, RoutedEventArgs e)
    {
        MicGateBox.Value = null;
        MicGateError.Text = "";
    }

    private void ClearMuteAll_Click(object sender, RoutedEventArgs e)
    {
        MuteAllBox.Value = null;
        MuteAllError.Text = "";
    }
}

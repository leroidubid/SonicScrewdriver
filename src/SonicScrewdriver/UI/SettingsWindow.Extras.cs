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

    private void InitExtras(AppSettings current, IAudioSessionService audio)
    {
        _audioService = audio;
        _deviceChoices = audio.GetDevices().Select(d => new DeviceChoice(d.Id, d.Name)).ToList();
        MuteAllBox.Value = current.MuteAllHotkey;
        SetupChordBox(MuteAllBox, MuteAllError);
        MicBox.Value = current.MicMuteHotkey;
        MicMixerBox.IsChecked = current.MicrophoneInMixer;
        SetupChordBox(MicBox, MicError);
        MicGateBox.Value = current.MicGateHotkey;
        SetupChordBox(MicGateBox, MicGateError);
        var gateChoices = _deviceChoices.ToList();
        if (current.MicGateDeviceId.Length > 0 && gateChoices.All(c => c.Id != current.MicGateDeviceId))
            gateChoices.Add(new DeviceChoice(current.MicGateDeviceId, (current.MicGateDeviceName.Length > 0 ? current.MicGateDeviceName : current.MicGateDeviceId) + Loc.T(" (not plugged in)")));
        var micChoices = Audio.CaptureDevices.List().Select(d => new DeviceChoice(d.Id, d.Name)).ToList();
        if (current.MicGateSourceId.Length > 0 && micChoices.All(c => c.Id != current.MicGateSourceId))
            micChoices.Add(new DeviceChoice(current.MicGateSourceId, (current.MicGateSourceName.Length > 0 ? current.MicGateSourceName : current.MicGateSourceId) + Loc.T(" (not plugged in)")));
        MicGateTargetBox.ItemsSource = AutoChoices;
        MicGateTargetBox.Text = current.MicGateTargetExe;
        MicGateSourceBox.ItemTemplate = LabelTemplate();
        MicGateSourceBox.ItemsSource = micChoices;
        MicGateSourceBox.SelectedValue = current.MicGateSourceId.Length > 0 ? current.MicGateSourceId : null;
        MicGateDeviceBox.ItemTemplate = LabelTemplate();
        MicGateDeviceBox.ItemsSource = gateChoices;
        MicGateDeviceBox.SelectedValue = current.MicGateDeviceId.Length > 0 ? current.MicGateDeviceId : null;
        MicGateHoldBox.IsChecked = current.MicGateHold;
        var hasCable = Audio.VirtualCables.IsInstalled();
        MicRelayOnBox.IsChecked = hasCable && current.MicRelayEnabled == true;
        MicRelayOnBox.IsEnabled = hasCable;
        MicRelayNoCable.Visibility = hasCable ? Visibility.Collapsed : Visibility.Visible;
        var hasSeveral = Audio.VirtualCables.HasSeveralCables();
        MicGateSwapBox.IsChecked = hasSeveral && current.MicGateSwap;
        MicGateSwapBox.IsEnabled = hasSeveral;
        MicGateSwapNeeds.Visibility = hasSeveral ? Visibility.Collapsed : Visibility.Visible;
        var cableChoices = _deviceChoices.ToList();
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
        foreach (var l in current.MaxVolumes) AddLimitRow(l);
        QuietHoursBox.IsChecked = current.QuietHoursEnabled;
        QuietLightBox.IsChecked = current.QuietFollowNightLight;
        QuietLightCapBox.Text = current.QuietNightLightCap.ToString();
        foreach (var w in current.QuietHours) AddQuietRow(w);
        InitProfiles(current);
        InitDucking(current);
        InitStreamer(current);
        InitPriority(current);
        InitRouting(current);
        NowPlayingBox.IsChecked = current.NowPlayingInMixer;
        _shortcutOnly.Add(NowPlayingBox);
        _shortcutOnly.Add(NowPlayingHint);
        ApplyCompetitiveState();
    }

    private void ReadExtras(AppSettings s)
    {
        s.MuteAllHotkey = MuteAllBox.Value;
        s.MicMuteHotkey = MicBox.Value;
        s.MicGateHotkey = MicGateBox.Value;
        var gate = MicGateDeviceBox.SelectedItem as DeviceChoice;
        s.MicGateDeviceId = gate?.Id ?? "";
        s.MicGateDeviceName = (gate?.Label ?? "").Replace(Loc.T(" (not plugged in)"), "");
        var source = MicGateSourceBox.SelectedItem as DeviceChoice;
        s.MicGateSourceId = source?.Id ?? "";
        s.MicGateSourceName = (source?.Label ?? "").Replace(Loc.T(" (not plugged in)"), "");
        s.MicGateTargetExe = BindingRowViewModel.ExeFromLabel(MicGateTargetBox.Text ?? "");
        s.MicGateHold = MicGateHoldBox.IsChecked == true;
        s.MicRelayEnabled = MicRelayOnBox.IsChecked == true;
        var cableOut = MicGateCableOutBox.SelectedItem as DeviceChoice;
        s.MicGateCableOutId = cableOut?.Id ?? "";
        s.MicGateCableOutName = s.MicGateCableOutId.Length > 0 ? (cableOut?.Label ?? "").Replace(Loc.T(" (not plugged in)"), "") : "";
        s.MicGateSwap = MicGateSwapBox.IsChecked == true;
        var cable = MicGateTargetCableBox.SelectedItem as DeviceChoice;
        s.MicGateTargetCableId = cable?.Id ?? "";
        s.MicGateTargetCableName = (cable?.Label ?? "").Replace(Loc.T(" (not plugged in)"), "");
        var cableMic = MicGateTargetMicBox.SelectedItem as DeviceChoice;
        s.MicGateTargetMicId = cableMic?.Id ?? "";
        s.MicGateTargetMicName = (cableMic?.Label ?? "").Replace(Loc.T(" (not plugged in)"), "");
        s.MicrophoneInMixer = MicMixerBox.IsChecked == true;
        s.Profiles = ReadProfiles();
        s.Ducking = ReadDucking();
        s.Streamer = ReadStreamer();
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

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using SonicScrewdriver.Audio;
using SonicScrewdriver.Localization;
using SonicScrewdriver.Media;

namespace SonicScrewdriver.UI;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Raise([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>One app row under a device. Setters push changes to that device's sessions.</summary>
public sealed class AppVolumeViewModel : ObservableObject
{
    private readonly IAudioSessionService _audio;
    private double _volume;
    private bool _muted;
    private ImageSource? _icon;

    public AppVolumeViewModel(IAudioSessionService audio, string deviceId, AudioApp app)
    {
        _audio = audio;
        DeviceId = deviceId;
        ExeName = app.ExeName;
        DisplayName = app.DisplayName;
        _icon = IconCache.Get(app.ExeName);
        _volume = Math.Round(app.Volume * 100);
        _muted = app.Muted;
    }

    public string DeviceId { get; }
    public string ExeName { get; }
    private string _displayName = "";

    public string DisplayName
    {
        get => _displayName;
        private set
        {
            if (value == _displayName) return;
            _displayName = value;
            Raise();
            Raise(nameof(VolumeLabel));
            Raise(nameof(MuteLabel));
        }
    }
    public ImageSource? Icon => _icon;

    /// <summary>What a screen reader says for the row's slider and mute button.</summary>
    public string VolumeLabel => Loc.F("Volume of {0}", DisplayName);
    public string MuteLabel => Loc.F("Mute {0}", DisplayName);

    private string _nowPlaying = "";
    private bool _isPlaying;

    /// <summary>"Artist — Title" of what the app plays; empty hides the line and its transport buttons.</summary>
    public string NowPlayingText
    {
        get => _nowPlaying;
        private set { if (value != _nowPlaying) { _nowPlaying = value; Raise(); Raise(nameof(HasNowPlaying)); } }
    }

    public bool HasNowPlaying => _nowPlaying.Length > 0;

    /// <summary>Segoe MDL2 glyph of the Play/Pause button: pause while playing.</summary>
    public string PlayGlyph => _isPlaying ? "\uE103" : "\uE102";

    public void SetNowPlaying(NowPlaying? info)
    {
        NowPlayingText = info?.Text ?? "";
        var playing = info?.IsPlaying == true;
        if (playing != _isPlaying) { _isPlaying = playing; Raise(nameof(PlayGlyph)); }
    }

    public double Volume
    {
        get => _volume;
        set
        {
            var v = Math.Round(Math.Clamp(value, 0, 100));
            var capped = Math.Round(_audio.Limits.Clamp(ExeName, (float)(v / 100)) * 100);
            if (capped < v)
            {
                // Above the app's maximum: the slider goes back to it (raised later, WPF ignores a change made while it sets the value).
                v = capped;
                System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => Raise(nameof(Volume)));
            }
            if (v == _volume) return;
            _volume = v;
            _audio.SetVolume(ExeName, (float)(v / 100), DeviceId);
            Raise();
            if (_muted && v > 0) Muted = false; // like the shortcuts: changing the level of a muted app unmutes it
        }
    }

    /// <summary>True while the slider thumb is held: refreshes from the service must not move it under the cursor.</summary>
    public bool Dragging { get; set; }

    public bool Muted
    {
        get => _muted;
        set
        {
            if (value == _muted) return;
            _muted = value;
            _audio.SetMute(ExeName, value, DeviceId); // set the clicked state, never toggle blindly
            Raise();
        }
    }

    /// <summary>Refresh from the service without writing back.</summary>
    public void Sync(AudioApp app)
    {
        DisplayName = app.DisplayName;
        var v = Math.Round(app.Volume * 100);
        if (v != _volume && !Dragging) { _volume = v; Raise(nameof(Volume)); }
        if (app.Muted != _muted) { _muted = app.Muted; Raise(nameof(Muted)); }
        if (_icon is null && IconCache.Get(ExeName) is { } icon) { _icon = icon; Raise(nameof(Icon)); }
    }
}

/// <summary>An output device: its own volume plus the apps playing on it.</summary>
public sealed class DeviceViewModel : ObservableObject
{
    private readonly IAudioSessionService _audio;
    private double _volume;
    private bool _muted;
    private bool _isDefault;

    public DeviceViewModel(IAudioSessionService audio, AudioDevice device, IReadOnlyList<string>? pinned = null, IReadOnlyCollection<string>? hidden = null)
    {
        _audio = audio;
        Id = device.Id;
        Name = device.Name;
        Sync(device, pinned, hidden);
    }

    public string Id { get; }
    public string Name { get; }
    public string VolumeLabel => Loc.F("Volume of {0}", Name);
    public string MuteLabel => Loc.F("Mute {0}", Name);
    public ObservableCollection<AppVolumeViewModel> Apps { get; } = new();

    private bool _collapsed;

    /// <summary>True while the flyout hides this (non-default) output behind its "other outputs" link.</summary>
    public bool Collapsed
    {
        get => _collapsed;
        set { if (value != _collapsed) { _collapsed = value; Raise(); } }
    }

    public bool IsDefault
    {
        get => _isDefault;
        private set { if (value != _isDefault) { _isDefault = value; Raise(); } }
    }

    public double Volume
    {
        get => _volume;
        set
        {
            var v = Math.Round(Math.Clamp(value, 0, 100));
            if (v == _volume) return;
            _volume = v;
            _audio.SetDeviceVolume(Id, (float)(v / 100));
            Raise();
            if (_muted && v > 0) Muted = false; // like the apps: changing the level of a muted output unmutes it
        }
    }

    /// <summary>True while the slider thumb is held (see <see cref="AppVolumeViewModel.Dragging"/>).</summary>
    public bool Dragging { get; set; }

    public bool Muted
    {
        get => _muted;
        set
        {
            if (value == _muted) return;
            _muted = value;
            _audio.SetDeviceMute(Id, value);
            Raise();
        }
    }

    /// <summary>Diff the device state and its app rows in place (no flicker, no lost slider drag).</summary>
    public void Sync(AudioDevice device, IReadOnlyList<string>? pinned = null, IReadOnlyCollection<string>? hidden = null)
    {
        IsDefault = device.IsDefault;
        var v = Math.Round(device.Volume * 100);
        if (v != _volume && !Dragging) { _volume = v; Raise(nameof(Volume)); }
        if (device.Muted != _muted) { _muted = device.Muted; Raise(nameof(Muted)); }

        var live = AppArrangement.Arrange(device.Apps, a => a.ExeName, pinned ?? Array.Empty<string>(), hidden ?? Array.Empty<string>());
        for (var i = Apps.Count - 1; i >= 0; i--)
            if (!live.Any(a => string.Equals(a.ExeName, Apps[i].ExeName, StringComparison.OrdinalIgnoreCase)))
                Apps.RemoveAt(i);
        for (var i = 0; i < live.Count; i++)
        {
            var existing = Apps.FirstOrDefault(a => string.Equals(a.ExeName, live[i].ExeName, StringComparison.OrdinalIgnoreCase));
            if (existing is null) Apps.Insert(Math.Min(i, Apps.Count), new AppVolumeViewModel(_audio, Id, live[i]));
            else
            {
                existing.Sync(live[i]);
                var at = Apps.IndexOf(existing);
                if (at != i && i < Apps.Count) Apps.Move(at, i); // pinned apps first
            }
        }
    }
}

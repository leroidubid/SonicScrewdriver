namespace SonicScrewdriver.Audio;

/// <summary>
/// "Mute everything": the first call mutes every app that is not muted yet (per-app mute: the Windows master volume
/// and the volume levels are never touched), the second restores each app's previous mute state exactly. With an app to
/// keep it is "mute the others"; "mute everything" then mutes the kept app too. Windows remembers the mute of an app that
/// quit meanwhile, so it is unmuted when it comes back (<see cref="RetryPending"/>).
/// </summary>
public sealed class MuteAll
{
    private readonly IAudioSessionService _audio;
    private readonly Func<long> _clock;
    private Dictionary<(string Device, string Exe), bool>? _saved;
    private readonly Dictionary<(string Device, string Exe), long> _waiting = new(new DeviceExeComparer()); // gone at the restore: until when (ms)
    private string? _kept;

    public MuteAll(IAudioSessionService audio, Func<long>? clock = null)
    {
        _audio = audio;
        _clock = clock ?? (() => Environment.TickCount64);
    }

    /// <summary>True between the mute and the restore.</summary>
    public bool Active => _saved is not null;

    /// <summary>True while only the other apps are muted (one app was kept).</summary>
    public bool Solo => _saved is not null && _kept is not null;

    /// <summary>True while some app that quit muted is still waited for.</summary>
    public bool HasWaiting => _waiting.Count > 0;

    /// <summary>Apps that stay out of it (hidden apps keep working: their volume is not touched).</summary>
    public IReadOnlyCollection<string> Excluded { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Mutes everything (or everything but <paramref name="keep"/>), or restores. Returns null when there was nothing to
    /// mute, otherwise whether apps are muted now (true) or were restored (false). While only the others are muted, a call
    /// without <paramref name="keep"/> mutes the kept app too.
    /// </summary>
    public bool? Toggle(string? keep = null)
    {
        var widen = Solo && keep is null;
        if (_saved is not null && !widen)
        {
            Restore();
            return false;
        }
        // Per device: an app with sessions on two outputs keeps the mute state each one had.
        var saved = _saved ?? new Dictionary<(string, string), bool>(new DeviceExeComparer());
        foreach (var device in _audio.GetDevices())
            foreach (var app in device.Apps)
            {
                if (Excluded.Contains(app.ExeName, StringComparer.OrdinalIgnoreCase)) continue;
                if (keep is not null && string.Equals(app.ExeName, keep, StringComparison.OrdinalIgnoreCase)) continue;
                var key = (device.Id, app.ExeName);
                // Still muted from an earlier round because the app was gone: its own state is "not muted".
                if (!saved.ContainsKey(key)) saved[key] = !_waiting.Remove(key) && app.Muted;
                if (!app.Muted) _audio.SetMute(app.ExeName, true, device.Id);
            }
        if (saved.Count == 0) return null;
        _saved = saved;
        _kept = keep;
        return true;
    }

    /// <summary>Puts every app back as it was; apps that are gone are waited for, apps that started meanwhile are left alone. No-op when not active.</summary>
    public void Restore()
    {
        if (_saved is null) return;
        var saved = _saved;
        _saved = null;
        _kept = null;
        foreach (var ((device, exe), wasMuted) in saved)
            if (!wasMuted && !_audio.SetMute(exe, false, device)) _waiting[(device, exe)] = _clock() + DuckLedger.WaitMs;
        RetryPending(); // an app from an earlier round may have come back during this one
    }

    /// <summary>Unmutes the apps that have come back since the restore (a no-op while a mute is active).</summary>
    public void RetryPending()
    {
        if (_saved is not null) return;
        var now = _clock();
        foreach (var ((device, exe), until) in _waiting.ToList())
            if (now > until || _audio.SetMute(exe, false, device)) _waiting.Remove((device, exe));
    }

    private sealed class DeviceExeComparer : IEqualityComparer<(string Device, string Exe)>
    {
        public bool Equals((string Device, string Exe) a, (string Device, string Exe) b) =>
            a.Device == b.Device && string.Equals(a.Exe, b.Exe, StringComparison.OrdinalIgnoreCase);
        public int GetHashCode((string Device, string Exe) k) => HashCode.Combine(k.Device, StringComparer.OrdinalIgnoreCase.GetHashCode(k.Exe));
    }
}

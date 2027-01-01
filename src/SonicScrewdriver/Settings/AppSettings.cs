using SonicScrewdriver.Bindings;
using SonicScrewdriver.Input;
using SonicScrewdriver.Localization;

namespace SonicScrewdriver.Settings;

public sealed class AppSettings
{
    public List<KeyBinding> Bindings { get; set; } = new();
    public bool StartWithWindows { get; set; }

    /// <summary>
    /// Switches off what an anti-cheat could flag: the keyboard hook (so all shortcuts), the OSD, the mouse wheel
    /// on the tray icon, and the process lookups behind app icons and friendly names.
    /// </summary>
    public bool CompetitiveMode { get; set; }

    /// <summary>
    /// Key combination that toggles competitive mode, e.g. "Ctrl+Alt+F9"; null or empty means none.
    /// Registered with RegisterHotKey, not the keyboard hook, so it works while competitive mode is on.
    /// </summary>
    public string? CompetitiveHotkey { get; set; }

    /// <summary>
    /// Programs that switch competitive mode on while they run (checked by exe name only, from the process list).
    /// Empty by default, so the feature is off until the user adds one.
    /// </summary>
    public List<AutoProgram> AutoPrograms { get; set; } = new();

    /// <summary>Physical keys that act as media keys (one key per action), for keyboards without them.</summary>
    public List<KeyRemap> KeyRemaps { get; set; } = new();

    /// <summary>Shortcuts on any key combination (not only media keys), registered with RegisterHotKey. Off in competitive mode.</summary>
    public List<FreeHotkey> FreeHotkeys { get; set; } = new();

    /// <summary>Exe names pinned to the top of each device list in the mixer, in pin order.</summary>
    public List<string> PinnedApps { get; set; } = new();

    /// <summary>Exe names not listed in the mixer (they keep working with shortcuts; their volume is not touched).</summary>
    public List<string> HiddenApps { get; set; } = new();

    /// <summary>
    /// Titles of the settings cards the user folded. Null: never configured, so every card starts folded. Empty: every card is open.
    /// </summary>
    public List<string>? CollapsedCards { get; set; }

    /// <summary>Output devices included in the cycle (MMDevice IDs); empty means every active device.</summary>
    public List<string> CycleDeviceIds { get; set; } = new();

    /// <summary>
    /// Key combination that mutes every app, then restores them on the second press (per-app mute, the Windows master
    /// is untouched); null or empty means none. Registered with RegisterHotKey; off in competitive mode.
    /// </summary>
    public string? MuteAllHotkey { get; set; }

    /// <summary>Maximum volume per app (1-100 %), applied to the sliders, shortcuts and commands; an app that goes above it is brought back.</summary>
    public List<AppLimit> MaxVolumes { get; set; } = new();

    /// <summary>Quiet hours: during each window the master volume never goes above its cap. Off in competitive mode.</summary>
    public bool QuietHoursEnabled { get; set; }
    public List<QuietWindow> QuietHours { get; set; } = new();

    /// <summary>Also cap the master volume (at QuietNightLightCap %) while the Windows night light is on.</summary>
    public bool QuietFollowNightLight { get; set; }
    public int QuietNightLightCap { get; set; } = 30;

    /// <summary>Named sets of volumes, applied from the tray menu, a shortcut, the command line or when a program starts.</summary>
    public List<VolumeProfile> Profiles { get; set; } = new();

    /// <summary>
    /// Shows what each app plays (title, artist) with Play/Pause, Previous and Next in its mixer row. Off by default; read
    /// only while the mixer is open, and never in competitive mode.
    /// </summary>
    public bool NowPlayingInMixer { get; set; }

    /// <summary>Apps that always play on a given output device, applied when the app's session appears. Off in competitive mode.</summary>
    public List<RoutingRule> RoutingRules { get; set; } = new();

    /// <summary>Choose the default output automatically from <see cref="DevicePriority"/>. Off by default and in competitive mode.</summary>
    public bool DevicePriorityEnabled { get; set; }

    /// <summary>Output devices from most to least wanted (MMDevice IDs): the default output becomes the first one that is plugged in.</summary>
    public List<DeviceRef> DevicePriority { get; set; } = new();

    /// <summary>Key combination that mutes and unmutes the default microphone; null or empty means none. Off in competitive mode.</summary>
    public string? MicMuteHotkey { get; set; }

    /// <summary>
    /// Shortcut that isolates the microphone: normally every app hears it through a virtual cable (the Windows default microphone
    /// is the cable's output); while the shortcut is held (or toggled on) only <see cref="MicGateTargetExe"/> hears it. Off in competitive mode.
    /// </summary>
    public string? MicGateHotkey { get; set; }

    /// <summary>The cable's input (output device, MMDevice ID) the microphone is relayed to, and its name for display.</summary>
    public string MicGateDeviceId { get; set; } = "";
    public string MicGateDeviceName { get; set; } = "";

    /// <summary>The real microphone (MMDevice ID and name): what the relay sends to the cable, and what the target app records from.</summary>
    public string MicGateSourceId { get; set; } = "";
    public string MicGateSourceName { get; set; } = "";

    /// <summary>The app that keeps hearing the real microphone while the others are cut (e.g. steam.exe). Set to the real microphone when it runs.</summary>
    public string MicGateTargetExe { get; set; } = "";

    /// <summary>
    /// The cable's output, the microphone everyone else uses: made the Windows default microphone while the relay runs, and the real
    /// microphone (<see cref="MicGateSourceId"/>) is put back when it stops, when the app closes or after a crash. Empty: left alone.
    /// </summary>
    public string MicGateCableOutId { get; set; } = "";
    public string MicGateCableOutName { get; set; } = "";

    /// <summary>True: the others are cut only while the shortcut is held. False: each press switches.</summary>
    public bool MicGateHold { get; set; } = true;

    /// <summary>
    /// Global switch of everything about the microphone relay (shortcut, cable, target app). Null in an older file: on when a relay
    /// shortcut was already set. Off: nothing runs and the settings card shows only this switch.
    /// </summary>
    public bool? MicRelayEnabled { get; set; }

    /// <summary>
    /// Swap mode (needs a second virtual cable): normally everyone but the target app hears you; while the shortcut is held only the
    /// target app does. The target app records from <see cref="MicGateTargetMicId"/> (the second cable's output), fed through <see cref="MicGateTargetCableId"/>.
    /// </summary>
    public bool MicGateSwap { get; set; }
    public string MicGateTargetCableId { get; set; } = "";
    public string MicGateTargetCableName { get; set; } = "";
    public string MicGateTargetMicId { get; set; } = "";
    public string MicGateTargetMicName { get; set; } = "";

    /// <summary>Shows the default microphone (volume and mute) at the bottom of the mixer. Off by default and in competitive mode.</summary>
    public bool MicrophoneInMixer { get; set; }

    /// <summary>Shows a message on screen when an audio device is plugged in or removed, or the Windows default device changes. Off in competitive mode.</summary>
    public bool NotifyDeviceChanges { get; set; } = true;

    /// <summary>Shows the on-screen messages (volume, mute, microphone relay, device changes...). Always off in competitive mode.</summary>
    public bool OsdEnabled { get; set; } = true;

    /// <summary>Shortcuts that switch an option on or off (option id from <see cref="OptionToggles"/> to chord). Empty by default.</summary>
    public Dictionary<string, string> ToggleHotkeys { get; set; } = new();

    /// <summary>Shows every card of the settings window. Off (default): only the basic cards; a search still finds the others.</summary>
    public bool ShowAdvancedSettings { get; set; }

    /// <summary>How long an on-screen message stays, in seconds (0.5 to 30).</summary>
    public double OsdSeconds { get; set; } = 1.5;

    /// <summary>Automatic ducking: lowers some apps while a voice app speaks. Off by default and in competitive mode.</summary>
    public DuckingSettings Ducking { get; set; } = new();

    /// <summary>Loudness leveling: lowers (never raises) apps that are much louder than the rest. Off by default and in competitive mode.</summary>
    public LevelingSettings Leveling { get; set; } = new();

    /// <summary>
    /// "Microphone per app": the shortcut <see cref="AppMicMuteHotkey"/> cuts the microphone for <see cref="AppMicMuteApps"/> only (they are routed to a
    /// silent recording endpoint, the others keep hearing it). Off by default and in competitive mode. Never saved as "muted": it starts unmuted.
    /// </summary>
    public bool AppMicMuteEnabled { get; set; }
    public string? AppMicMuteHotkey { get; set; }
    public List<string> AppMicMuteApps { get; set; } = new();

    /// <summary>Streamer mode: lowers some apps while the user speaks into the microphone. Off by default and in competitive mode.</summary>
    public StreamerSettings Streamer { get; set; } = new();

    /// <summary>Asks GitHub for a newer release shortly after the app starts (one request, a notification when there is one). Off by default; never in competitive mode.</summary>
    public bool CheckUpdatesAtStart { get; set; }

    /// <summary>Version (x.y.z) the user chose to skip: the startup check no longer mentions it. The manual check still offers it.</summary>
    public string SkippedUpdateVersion { get; set; } = "";

    /// <summary>Language of the interface: "auto" (the Windows display language), "en" or "fr". Read at startup.</summary>
    public string Language { get; set; } = "auto";

    /// <summary>Colour theme: "dark" (default), "light" or "highcontrast". Read at startup.</summary>
    public string Theme { get; set; } = "dark";

    public static AppSettings CreateDefault() => new()
    {
        Bindings = { new KeyBinding(Modifiers.Ctrl, Target.Foreground, 5) },
    };

    /// <summary>Returns user-facing error messages; empty when valid.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        var seen = new HashSet<Modifiers>();
        for (var i = 0; i < Bindings.Count; i++)
        {
            var b = Bindings[i];
            var label = Loc.F("Row {0}", i + 1);
            if (b.Modifiers == Modifiers.None)
                errors.Add(Loc.F("{0}: choose at least one modifier.", label));
            else if (!seen.Add(b.Modifiers))
                errors.Add(Loc.F("{0}: this modifier combination is already used.", label));
            if (b.StepPercent is < 1 or > 50)
                errors.Add(Loc.F("{0}: step must be between 1 and 50 %.", label));
            if (b.Target is null || (b.Target.Kind == TargetKind.Process && string.IsNullOrWhiteSpace(b.Target.ExeName)))
                errors.Add(Loc.F("{0}: enter a target application.", label));
        }
        var remapKeys = new HashSet<int>();
        var remapActions = new HashSet<MediaKey>();
        foreach (var r in KeyRemaps)
        {
            if (!KeyNames.TryGetVirtualKey(r.Key, out var vk) || !KeyNames.IsRemappable(vk))
                errors.Add(Loc.F("Media keys: \"{0}\" cannot be used (function keys, navigation keys and numpad only).", r.Key));
            else if (!remapKeys.Add(vk)) errors.Add(Loc.F("Media keys: {0} is assigned to two actions.", KeyNames.NameOf(vk)));
            if (!remapActions.Add(r.Action)) errors.Add(Loc.F("Media keys: {0} has two keys.", r.Action));
        }
        var programs = new HashSet<string>();
        for (var i = 0; i < AutoPrograms.Count; i++)
        {
            var exe = Target.NormalizeExe(AutoPrograms[i].ExeName);
            if (exe.Length == 0) errors.Add(Loc.F("Automatic mode, row {0}: enter a program name, e.g. valorant.exe.", i + 1));
            else if (!programs.Add(exe)) errors.Add(Loc.F("Automatic mode, row {0}: {1} is already in the list.", i + 1, exe));
        }
        if (!string.IsNullOrWhiteSpace(CompetitiveHotkey) && !Hotkey.TryParse(CompetitiveHotkey, out _))
            errors.Add(Loc.T("Competitive mode shortcut: use at least one modifier plus a key, e.g. Ctrl+Alt+F9."));
        var chords = new HashSet<Hotkey>();
        if (Hotkey.TryParse(CompetitiveHotkey, out var modeChord))
        {
            chords.Add(modeChord);
            // It stays registered in competitive mode: a mouse button would keep the mouse hook installed there.
            if (MouseHotkeyHook.IsMouseButton(modeChord.VirtualKey)) errors.Add(Loc.T("The competitive mode shortcut cannot use a mouse button."));
        }
        for (var i = 0; i < FreeHotkeys.Count; i++)
        {
            var f = FreeHotkeys[i];
            var label = Loc.F("Free shortcut {0}", i + 1);
            if (f.Target is null || (f.Target.Kind == TargetKind.Process && string.IsNullOrWhiteSpace(f.Target.ExeName)))
                errors.Add(Loc.F("{0}: enter a target application.", label));
            if (f.StepPercent is < 1 or > 50)
                errors.Add(Loc.F("{0}: step must be between 1 and 50 %.", label));
            if (!Enum.IsDefined(f.Action)) errors.Add(Loc.F("{0}: choose an action.", label));
            if (!f.TryGetHotkey(out var chord))
                errors.Add(Loc.F("{0}: record a key combination (at least one of Ctrl, Alt, Shift or Win, plus a key).", label));
            else if (!chords.Add(chord))
                errors.Add(Loc.F("{0}: {1} is already used by another shortcut.", label, chord));
        }
        var limited = new HashSet<string>();
        for (var i = 0; i < MaxVolumes.Count; i++)
        {
            var exe = Target.NormalizeExe(MaxVolumes[i]?.ExeName ?? "");
            var label = Loc.F("Maximum volume, row {0}", i + 1);
            if (exe.Length == 0) errors.Add(Loc.F("{0}: enter an app name, e.g. chrome.exe.", label));
            else if (!limited.Add(exe)) errors.Add(Loc.F("{0}: {1} is already in the list.", label, exe));
            if (MaxVolumes[i]?.Percent is null or < 1 or > 100) errors.Add(Loc.F("{0}: the maximum must be between 1 and 100 %.", label));
        }
        for (var i = 0; i < QuietHours.Count; i++)
        {
            var w = QuietHours[i];
            var label = Loc.F("Quiet hours, row {0}", i + 1);
            if (!Audio.NightCap.TryParseTime(w?.Start, out var from) || !Audio.NightCap.TryParseTime(w?.End, out var to)) errors.Add(Loc.F("{0}: times must look like 23:00.", label));
            else if (from == to) errors.Add(Loc.F("{0}: start and end must differ.", label));
            if (w?.CapPercent is null or < 1 or > 100) errors.Add(Loc.F("{0}: the cap must be between 1 and 100 %.", label));
        }
        if (QuietFollowNightLight && QuietNightLightCap is < 1 or > 100) errors.Add(Loc.T("Night light: the cap must be between 1 and 100 %."));
        var profileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < Profiles.Count; i++)
        {
            var p = Profiles[i];
            var label = Loc.F("Profile {0}", i + 1);
            if (string.IsNullOrWhiteSpace(p?.Name)) { errors.Add(Loc.F("{0}: enter a name.", label)); continue; }
            label = Loc.F("Profile \"{0}\"", p.Name.Trim());
            if (p.Name.Trim().Length > VolumeProfile.MaxNameLength) errors.Add(Loc.F("{0}: the name is limited to {1} characters.", label, VolumeProfile.MaxNameLength));
            if (!profileNames.Add(p.Name.Trim())) errors.Add(Loc.F("{0}: another profile has the same name.", label));
            if (p.MasterVolume is < 0 or > 100) errors.Add(Loc.F("{0}: the master volume must be between 0 and 100 %.", label));
            var exes = new HashSet<string>();
            foreach (var a in p.Apps ?? new List<ProfileApp>())
            {
                var exe = Target.NormalizeExe(a?.ExeName ?? "");
                if (exe.Length == 0) errors.Add(Loc.F("{0}: an app row has no name.", label));
                else if (!exes.Add(exe)) errors.Add(Loc.F("{0}: {1} appears twice.", label, exe));
                if (a is not null && a.Volume is < 0 or > 100) errors.Add(Loc.F("{0}: the volume of {1} must be between 0 and 100 %.", label, exe));
            }
            ValidateChord(p.Hotkey, Loc.F("{0} shortcut", label), chords, errors);
        }
        var routed = new HashSet<string>();
        for (var i = 0; i < RoutingRules.Count; i++)
        {
            var exe = Target.NormalizeExe(RoutingRules[i]?.ExeName ?? "");
            var label = Loc.F("Routing, row {0}", i + 1);
            if (exe.Length == 0) errors.Add(Loc.F("{0}: enter an app name, e.g. spotify.exe.", label));
            else if (!routed.Add(exe)) errors.Add(Loc.F("{0}: {1} is already in the list.", label, exe));
            if (string.IsNullOrWhiteSpace(RoutingRules[i]?.DeviceId)) errors.Add(Loc.F("{0}: choose an output device.", label));
        }
        if (DevicePriorityEnabled && DevicePriority.Count == 0)
            errors.Add(Loc.T("Output device priority: add at least one device, or turn the list off."));
        if (DevicePriority.Any(d => string.IsNullOrWhiteSpace(d?.Id))) errors.Add(Loc.T("Output device priority: a device has no identifier."));
        if (DevicePriority.Where(d => d is not null).GroupBy(d => d.Id).Any(g => g.Count() > 1)) errors.Add(Loc.T("Output device priority: a device is listed twice."));
        errors.AddRange((Ducking ?? new DuckingSettings()).Validate());
        errors.AddRange((Streamer ?? new StreamerSettings()).Validate());
        ValidateChord(MuteAllHotkey, Loc.T("Mute everything shortcut"), chords, errors, allowBare: true);
        ValidateChord(MicMuteHotkey, Loc.T("Microphone shortcut"), chords, errors, allowBare: true);
        if (MicRelayEnabled == true) ValidateRelay(chords, errors);
        foreach (var toggle in OptionToggles.All)
            if (ToggleHotkeys.TryGetValue(toggle.Id, out var toggleChord)) ValidateChord(toggleChord, Loc.F("{0} shortcut", Loc.T(toggle.Label)), chords, errors);
        if (AppMicMuteEnabled)
        {
            ValidateChord(AppMicMuteHotkey, Loc.T("Microphone per app shortcut"), chords, errors, allowBare: true);
            if ((AppMicMuteApps?.Count ?? 0) == 0) errors.Add(Loc.T("Microphone per app: add at least one app."));
        }
        return errors;
    }

    private void ValidateRelay(HashSet<Hotkey> chords, List<string> errors)
    {
        ValidateChord(MicGateHotkey, Loc.T("Microphone relay shortcut"), chords, errors, allowBare: true);
        var gateUsed = !string.IsNullOrWhiteSpace(MicGateHotkey) || !string.IsNullOrWhiteSpace(MicGateTargetExe);
        if (gateUsed && string.IsNullOrWhiteSpace(MicGateSourceId))
            errors.Add(Loc.T("Microphone relay: choose your real microphone."));
        if (gateUsed && string.IsNullOrWhiteSpace(MicGateDeviceId))
            errors.Add(Loc.T("Microphone relay: choose the cable input the microphone is sent to."));
        if (!string.IsNullOrWhiteSpace(MicGateHotkey) && string.IsNullOrWhiteSpace(MicGateTargetExe))
            errors.Add(Loc.T("Microphone relay: choose the app that keeps hearing you."));
        if (MicGateSwap)
        {
            if (string.IsNullOrWhiteSpace(MicGateTargetCableId) || string.IsNullOrWhiteSpace(MicGateTargetMicId))
                errors.Add(Loc.T("Microphone relay: choose the second cable (its input and its output) for the app."));
            else if (string.Equals(MicGateTargetCableId.Trim(), MicGateDeviceId?.Trim(), StringComparison.OrdinalIgnoreCase))
                errors.Add(Loc.T("Microphone relay: the second cable must differ from the first."));
        }
    }

    /// <summary>Empty is fine; otherwise a valid chord that no other shortcut uses.</summary>
    private static void ValidateChord(string? text, string label, HashSet<Hotkey> chords, List<string> errors, bool allowBare = false)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        if (!Hotkey.TryParse(text, out var chord, allowBare))
            errors.Add(allowBare
                ? Loc.F("{0}: use a modifier plus a key, e.g. Ctrl+Alt+M, or a key that does not type (F1-F24, Pause...).", label)
                : Loc.F("{0}: use at least one modifier plus a key, e.g. Ctrl+Alt+M.", label));
        else if (!chords.Add(chord))
            errors.Add(Loc.F("{0}: {1} is already used by another shortcut.", label, chord));
    }

    /// <summary>The chord in canonical text, or null when it is empty, invalid or already taken (the first one wins).</summary>
    public static string? TakeChord(string? text, HashSet<Hotkey> seen, bool allowBare = false) =>
        Hotkey.TryParse(text, out var chord, allowBare) && seen.Add(chord) ? chord.ToString() : null;

    /// <summary>"auto", "en" or "fr" (case ignored); anything else becomes "auto".</summary>
    public static string SanitizeLanguage(string? language)
    {
        var l = (language ?? "").Trim().ToLowerInvariant();
        return l is "en" or "fr" ? l : "auto";
    }

    /// <summary>"dark", "light" or "highcontrast" (case ignored); anything else becomes "dark".</summary>
    public static string SanitizeTheme(string? theme)
    {
        var t = (theme ?? "").Trim().ToLowerInvariant();
        return t is "light" or "highcontrast" ? t : "dark";
    }

    /// <summary>Trimmed card titles, no empty entries, no duplicates (case ignored); order kept.</summary>
    public static List<string> SanitizeCardList(IEnumerable<string>? titles)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (var t in titles ?? Array.Empty<string>())
        {
            var title = (t ?? "").Trim();
            if (title.Length > 0 && title.Length <= 80 && seen.Add(title)) result.Add(title);
        }
        return result;
    }

    /// <summary>"Spotify" / " SPOTIFY.EXE " → "spotify.exe", no empty entries, no duplicates; order kept.</summary>
    public static List<string> SanitizeExeList(IEnumerable<string>? exes)
    {
        var seen = new HashSet<string>();
        var result = new List<string>();
        foreach (var e in exes ?? Array.Empty<string>())
        {
            var exe = Target.NormalizeExe(e ?? "");
            if (exe.Length > 0 && seen.Add(exe)) result.Add(exe);
        }
        return result;
    }
}

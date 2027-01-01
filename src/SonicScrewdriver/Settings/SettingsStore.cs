using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SonicScrewdriver.Settings;

public sealed class SettingsStore
{
    internal static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;

    public SettingsStore(string path) => _path = path;

    public static string DefaultPath { get; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SonicScrewdriver", "settings.json");

    public bool RecoveredFromCorruption { get; private set; }

    /// <summary>After a corrupt file: true when the copy of the last file that loaded was used instead of the defaults.</summary>
    public bool RestoredLastGood { get; private set; }

    /// <summary>The file was there but could not be read at the last load (locked): the first save keeps a copy of it.</summary>
    public bool Unreadable { get; private set; }

    private string LastGoodPath => _path + ".good";

    public AppSettings Load()
    {
        RecoveredFromCorruption = false;
        RestoredLastGood = false;
        Unreadable = false;
        if (!File.Exists(_path)) return AppSettings.CreateDefault();
        var json = ReadWithRetry();
        if (json is null)
        {
            // Locked (antivirus, sync client) or unreadable: leave the file alone and run with the last good copy, else the defaults.
            Unreadable = true;
            return TryReadLastGood() ?? AppSettings.CreateDefault();
        }
        try
        {
            var s = Parse(json);
            try { File.WriteAllText(LastGoodPath, json); }
            catch (Exception io) when (io is IOException or UnauthorizedAccessException) { }
            return s;
        }
        catch (Exception ex) when (IsCorrupt(ex))
        {
            try
            {
                File.Copy(_path, _path + ".bak", overwrite: true);
                File.Delete(_path);
            }
            catch (Exception io) when (io is IOException or UnauthorizedAccessException) { }
            RecoveredFromCorruption = true;
            return LoadLastGood() ?? AppSettings.CreateDefault();
        }
    }

    private string? ReadWithRetry()
    {
        for (var attempt = 1; ; attempt++)
        {
            try { return File.ReadAllText(_path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == 3) return null;
                Thread.Sleep(100); // a scanner or a sync client holds it for a moment
            }
        }
    }

    private AppSettings? TryReadLastGood()
    {
        try { return File.Exists(LastGoodPath) ? Parse(File.ReadAllText(LastGoodPath)) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException || IsCorrupt(ex)) { return null; }
    }

    private static AppSettings Parse(string json) =>
        Normalize(JsonSerializer.Deserialize<AppSettings>(json, Options) ?? throw new JsonException("empty"));

    private static bool IsCorrupt(Exception ex) => ex is JsonException or NotSupportedException or InvalidOperationException;

    /// <summary>The last file that loaded, put back as settings.json; null when there is none or it cannot be used.</summary>
    private AppSettings? LoadLastGood()
    {
        try
        {
            if (!File.Exists(LastGoodPath)) return null;
            var s = Parse(File.ReadAllText(LastGoodPath));
            File.Copy(LastGoodPath, _path, overwrite: true);
            RestoredLastGood = true;
            return s;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException || IsCorrupt(ex)) { return null; }
    }

    /// <summary>
    /// Makes a freshly parsed object safe: defaults for missing parts, normalized names, clamped numbers, duplicate chords dropped.
    /// Shared by loading the settings file and by importing a file (<see cref="SettingsTransfer"/>).
    /// </summary>
    internal static AppSettings Normalize(AppSettings s)
    {
        s.Bindings ??= AppSettings.CreateDefault().Bindings;
        s.Bindings = Sanitize(s.Bindings);
        s.CycleDeviceIds ??= new List<string>();
        s.AutoPrograms = SanitizePrograms(s.AutoPrograms);
        s.KeyRemaps = SanitizeRemaps(s.KeyRemaps);
        s.HiddenApps = AppSettings.SanitizeExeList(s.HiddenApps);
        if (s.CollapsedCards is not null) s.CollapsedCards = AppSettings.SanitizeCardList(s.CollapsedCards);
        s.Language = AppSettings.SanitizeLanguage(s.Language);
        s.Theme = AppSettings.SanitizeTheme(s.Theme);
        s.PinnedApps = AppSettings.SanitizeExeList(s.PinnedApps).Where(p => !s.HiddenApps.Contains(p)).ToList();
        s.FreeHotkeys = SanitizeFreeHotkeys(s.FreeHotkeys, s.CompetitiveHotkey);
        var chords = new HashSet<Input.Hotkey>(s.FreeHotkeys.Select(f => { f.TryGetHotkey(out var c); return c; }));
        if (Input.Hotkey.TryParse(s.CompetitiveHotkey, out var modeChord)) chords.Add(modeChord);
        s.MaxVolumes = SanitizeLimits(s.MaxVolumes);
        s.QuietHours = Audio.NightCap.Sanitize(s.QuietHours);
        s.QuietNightLightCap = Math.Clamp(s.QuietNightLightCap, 1, 100);
        s.OsdSeconds = double.IsFinite(s.OsdSeconds) ? Math.Clamp(s.OsdSeconds, 0.5, 30) : 1.5;
        s.RoutingRules = SanitizeRouting(s.RoutingRules);
        s.DevicePriority = SanitizeDevices(s.DevicePriority);
        s.MuteAllHotkey = AppSettings.TakeChord(s.MuteAllHotkey, chords, allowBare: true);
        s.Ducking = DuckingSettings.Sanitize(s.Ducking);
        s.Leveling = LevelingSettings.Sanitize(s.Leveling);
        s.Streamer = StreamerSettings.Sanitize(s.Streamer);
        s.MicMuteHotkey = AppSettings.TakeChord(s.MicMuteHotkey, chords, allowBare: true);
        s.MicGateHotkey = AppSettings.TakeChord(s.MicGateHotkey, chords, allowBare: true);
        s.MicGateDeviceId = (s.MicGateDeviceId ?? "").Trim();
        s.MicGateDeviceName = (s.MicGateDeviceName ?? "").Trim();
        s.MicGateSourceId = (s.MicGateSourceId ?? "").Trim();
        s.MicGateSourceName = (s.MicGateSourceName ?? "").Trim();
        s.MicGateTargetExe = Bindings.Target.NormalizeExe(s.MicGateTargetExe ?? "");
        s.MicGateCableOutId = (s.MicGateCableOutId ?? "").Trim();
        s.MicGateCableOutName = (s.MicGateCableOutName ?? "").Trim();
        s.MicGateTargetCableId = (s.MicGateTargetCableId ?? "").Trim();
        s.MicGateTargetCableName = (s.MicGateTargetCableName ?? "").Trim();
        s.MicGateTargetMicId = (s.MicGateTargetMicId ?? "").Trim();
        s.MicGateTargetMicName = (s.MicGateTargetMicName ?? "").Trim();
        s.AppMicMuteHotkey = AppSettings.TakeChord(s.AppMicMuteHotkey, chords, allowBare: true);
        s.AppMicMuteApps = AppSettings.SanitizeExeList(s.AppMicMuteApps);
        s.MicRelayEnabled ??= !string.IsNullOrEmpty(s.MicGateHotkey);
        s.Profiles = VolumeProfile.Sanitize(s.Profiles, chords);
        var toggles = new Dictionary<string, string>();
        foreach (var toggle in OptionToggles.All)
            if (s.ToggleHotkeys is not null && s.ToggleHotkeys.TryGetValue(toggle.Id, out var chord) && AppSettings.TakeChord(chord, chords) is { } taken) toggles[toggle.Id] = taken;
        s.ToggleHotkeys = toggles;
        s.CompetitiveHotkey = Input.Hotkey.TryParse(s.CompetitiveHotkey, out var hotkey) && !Input.MouseHotkeyHook.IsMouseButton(hotkey.VirtualKey) ? hotkey.ToString() : null;
        return s;
    }

    /// <summary>
    /// Makes hand-edited rows safe: normalizes exe names, clamps the step to 1–50 %,
    /// drops rows without a modifier or target, and keeps the first of duplicate modifier sets.
    /// </summary>
    private static List<Bindings.KeyBinding> Sanitize(List<Bindings.KeyBinding> rows)
    {
        var seen = new HashSet<Input.Modifiers>();
        var result = new List<Bindings.KeyBinding>();
        foreach (var b in rows)
        {
            if (b?.Target is null || b.Modifiers == Input.Modifiers.None) continue;
            var target = b.Target.Kind switch
            {
                Bindings.TargetKind.Process => Bindings.Target.Process(b.Target.ExeName ?? ""),
                Bindings.TargetKind.OutputDevice => Bindings.Target.OutputDevice,
                _ => Bindings.Target.Foreground,
            };
            if (target.Kind == Bindings.TargetKind.Process && string.IsNullOrEmpty(target.ExeName)) continue;
            if (!seen.Add(b.Modifiers)) continue;
            result.Add(b with { Target = target, StepPercent = Math.Clamp(b.StepPercent, 1, 50) });
        }
        return result;
    }

    /// <summary>
    /// Keeps free hotkeys with a valid chord (canonical text) and target, clamps the step to 1–50 %, and keeps the
    /// first of duplicate chords; a chord equal to the competitive-mode shortcut is dropped.
    /// </summary>
    internal static List<FreeHotkey> SanitizeFreeHotkeys(List<FreeHotkey>? hotkeys, string? competitiveChord)
    {
        var seen = new HashSet<Input.Hotkey>();
        if (Input.Hotkey.TryParse(competitiveChord, out var modeChord)) seen.Add(modeChord);
        var result = new List<FreeHotkey>();
        foreach (var f in hotkeys ?? new List<FreeHotkey>())
        {
            if (f?.Target is null || !Enum.IsDefined(f.Action) || !f.TryGetHotkey(out var chord) || !seen.Add(chord)) continue;
            var target = f.Target.Kind switch
            {
                Bindings.TargetKind.Process => Bindings.Target.Process(f.Target.ExeName ?? ""),
                Bindings.TargetKind.OutputDevice => Bindings.Target.OutputDevice,
                _ => Bindings.Target.Foreground,
            };
            if (target.Kind == Bindings.TargetKind.Process && string.IsNullOrEmpty(target.ExeName)) { seen.Remove(chord); continue; }
            result.Add(f with { Chord = chord.ToString(), Target = target, StepPercent = Math.Clamp(f.StepPercent, 1, 50) });
        }
        return result;
    }

    /// <summary>Keeps valid remaps with canonical key names; the first entry wins for a key and for an action.</summary>
    internal static List<KeyRemap> SanitizeRemaps(List<KeyRemap>? remaps)
    {
        var keys = new HashSet<int>();
        var actions = new HashSet<Input.MediaKey>();
        var result = new List<KeyRemap>();
        foreach (var r in remaps ?? new List<KeyRemap>())
        {
            if (r?.Key is null || !Enum.IsDefined(r.Action)) continue;
            if (!Input.KeyNames.TryGetVirtualKey(r.Key, out var vk) || !Input.KeyNames.IsRemappable(vk)) continue;
            if (keys.Contains(vk) || actions.Contains(r.Action)) continue;
            keys.Add(vk);
            actions.Add(r.Action);
            result.Add(new KeyRemap(r.Action, Input.KeyNames.NameOf(vk)!));
        }
        return result;
    }

    /// <summary>Normalizes exe names, drops rules without an app or device, keeps the first rule of an app.</summary>
    internal static List<RoutingRule> SanitizeRouting(List<RoutingRule>? rules)
    {
        var seen = new HashSet<string>();
        var result = new List<RoutingRule>();
        foreach (var r in rules ?? new List<RoutingRule>())
        {
            var exe = Bindings.Target.NormalizeExe(r?.ExeName ?? "");
            var id = (r?.DeviceId ?? "").Trim();
            if (exe.Length > 0 && id.Length > 0 && seen.Add(exe)) result.Add(new RoutingRule(exe, id, (r!.DeviceName ?? "").Trim()));
        }
        return result;
    }

    /// <summary>Drops devices without an id and keeps the first of duplicates; order kept.</summary>
    internal static List<DeviceRef> SanitizeDevices(List<DeviceRef>? devices)
    {
        var seen = new HashSet<string>();
        var result = new List<DeviceRef>();
        foreach (var d in devices ?? new List<DeviceRef>())
        {
            var id = (d?.Id ?? "").Trim();
            if (id.Length > 0 && seen.Add(id)) result.Add(new DeviceRef(id, (d!.Name ?? "").Trim()));
        }
        return result;
    }

    /// <summary>Normalizes exe names, clamps the percentage to 1-100, drops empty entries and keeps the first of duplicates.</summary>
    internal static List<AppLimit> SanitizeLimits(List<AppLimit>? limits)
    {
        var seen = new HashSet<string>();
        var result = new List<AppLimit>();
        foreach (var l in limits ?? new List<AppLimit>())
        {
            var exe = Bindings.Target.NormalizeExe(l?.ExeName ?? "");
            if (exe.Length > 0 && seen.Add(exe)) result.Add(new AppLimit(exe, Math.Clamp(l!.Percent, 1, 100)));
        }
        return result;
    }

    /// <summary>Normalizes exe names, drops empty entries and keeps the first of duplicates.</summary>
    internal static List<AutoProgram> SanitizePrograms(List<AutoProgram>? programs)
    {
        var seen = new HashSet<string>();
        var result = new List<AutoProgram>();
        foreach (var p in programs ?? new List<AutoProgram>())
        {
            var exe = Bindings.Target.NormalizeExe(p?.ExeName ?? "");
            if (exe.Length > 0 && seen.Add(exe)) result.Add(new AutoProgram(exe, p!.Enabled));
        }
        return result;
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_path)!);
        if (Unreadable && File.Exists(_path))
        {
            File.Copy(_path, _path + ".bak", overwrite: true); // never replace a file that was not read without a copy
            Unreadable = false;
        }
        KeepAsLastGood();
        var tmp = _path + ".tmp";
        using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(JsonSerializer.SerializeToUtf8Bytes(settings, Options));
            stream.Flush(flushToDisk: true); // a power cut must not leave an empty file behind the rename
        }
        File.Move(tmp, _path, overwrite: true);
    }

    /// <summary>The version being replaced becomes the last good copy, when it still loads.</summary>
    private void KeepAsLastGood()
    {
        try
        {
            if (!File.Exists(_path)) return;
            var json = File.ReadAllText(_path);
            _ = Parse(json);
            File.WriteAllText(LastGoodPath, json);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException || IsCorrupt(ex)) { }
    }
}

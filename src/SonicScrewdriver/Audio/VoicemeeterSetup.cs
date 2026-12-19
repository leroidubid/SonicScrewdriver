namespace SonicScrewdriver.Audio;

public enum SetupStatus { Ready, NotInstalled, StandardOnly, CouldNotStart, Failed }

/// <summary>One parameter the setup wrote: its value before and after (read back from Voicemeeter).</summary>
public sealed record ParamChange(string Name, float Before, float After);

public sealed record VoicemeeterReport(SetupStatus Status, int Type, IReadOnlyList<ParamChange> Changes);

/// <summary>
/// Decides which Voicemeeter parameters give the relay its two cables, and applies them. Cable 1 is the virtual input
/// "Voicemeeter Input" (strip VAIO) sent only to bus B1: apps record "Voicemeeter Out B1". Cable 2 is "Voicemeeter AUX Input"
/// (strip AUX) sent only to B2. Nothing goes to the hardware outputs (A1..A5), so the voice never plays in the speakers.
/// The hardware strips (microphone included) are taken off the B buses, so no voice bypasses the relay. Nothing else is touched:
/// no A bus of a hardware strip, no gain, mute or hardware choice.
/// </summary>
public static class VoicemeeterSetup
{
    public const int Standard = 1, Banana = 2, Potato = 3;

    /// <summary>
    /// Index of the VAIO (cable 1) or AUX (cable 2) strip. The virtual strips follow the hardware ones: Standard 2 hardware + 1 virtual,
    /// Banana 3 hardware + VAIO, AUX (VAIO = 3, AUX = 4), Potato 5 hardware + VAIO, AUX, VAIO3 (VAIO = 5, AUX = 6).
    /// -1 when this type has no such strip.
    /// </summary>
    public static int VirtualStrip(int type, int cable) => (type, cable) switch
    {
        (Banana, 1) => 3, (Banana, 2) => 4,
        (Potato, 1) => 5, (Potato, 2) => 6,
        _ => -1,
    };

    /// <summary>Number of usable cables: Banana and Potato 2 (buses B1, B2); Standard has no B bus, so none can be isolated.</summary>
    public static int CableCount(int type) => type is Banana or Potato ? 2 : 0;

    private static int HardwareBuses(int type) => type == Potato ? 5 : 3; // A1..A5 on Potato, A1..A3 on Banana
    private static int VirtualBuses(int type) => type == Potato ? 3 : 2;  // B1..B3 on Potato, B1..B2 on Banana

    /// <summary>The (parameter, value) writes for one cable, in order: its own strip only, B(cable) on and everything else off. Empty when unavailable.</summary>
    public static IReadOnlyList<(string Name, float Value)> Plan(int type, int cable)
    {
        var strip = VirtualStrip(type, cable);
        if (strip < 0) return Array.Empty<(string, float)>();
        var list = new List<(string, float)>();
        for (var a = 1; a <= HardwareBuses(type); a++) list.Add(($"Strip[{strip}].A{a}", 0f));
        for (var b = 1; b <= VirtualBuses(type); b++) list.Add(($"Strip[{strip}].B{b}", b == cable ? 1f : 0f));
        return list;
    }

    /// <summary>Pure: the whole plan for a type (cable 1 then cable 2).</summary>
    public static IReadOnlyList<(string Name, float Value)> FullPlan(int type) =>
        HardwarePlan(type).Concat(Plan(type, 1)).Concat(Plan(type, 2)).ToList();

    /// <summary>
    /// Every hardware strip (microphone included) is taken off all B buses, so no voice reaches a cable except through the relay.
    /// A buses (speakers) are left alone. Empty when the type has no cables.
    /// </summary>
    public static IReadOnlyList<(string Name, float Value)> HardwarePlan(int type)
    {
        var first = VirtualStrip(type, 1);
        var list = new List<(string, float)>();
        for (var strip = 0; strip < first; strip++)
            for (var b = 1; b <= VirtualBuses(type); b++) list.Add(($"Strip[{strip}].B{b}", 0f));
        return list;
    }

    /// <summary>
    /// Logs in, starts Voicemeeter when it is not running (waits up to <paramref name="timeoutMs"/>), writes the plan, reads every value back, logs out.
    /// <paramref name="runType"/> is the edition to start when none runs (3 Potato, 2 Banana). <paramref name="sleep"/> is injected for tests.
    /// </summary>
    public static VoicemeeterReport Apply(IVoicemeeterRemote remote, int runType, Action<int> sleep, int timeoutMs = 5000)
    {
        var login = remote.Login();
        if (login < 0) return new(SetupStatus.CouldNotStart, 0, Array.Empty<ParamChange>());
        try
        {
            var type = 0;
            var ok = login == 0 && remote.GetVoicemeeterType(out type) == 0;
            if (!ok)
            {
                // Login 1 = the client works but Voicemeeter is not running: start it, then poll until it answers.
                if (remote.RunVoicemeeter(runType) < 0) return new(SetupStatus.CouldNotStart, 0, Array.Empty<ParamChange>());
                for (var waited = 0; waited <= timeoutMs && !ok; waited += 250)
                {
                    sleep(250);
                    ok = remote.GetVoicemeeterType(out type) == 0 && type > 0;
                }
                if (!ok) return new(SetupStatus.CouldNotStart, 0, Array.Empty<ParamChange>());
            }
            if (CableCount(type) == 0) return new(SetupStatus.StandardOnly, type, Array.Empty<ParamChange>());
            remote.IsParametersDirty(); // values can be read once this was called
            var plan = FullPlan(type);
            var before = plan.ToDictionary(p => p.Name, p => Read(remote, p.Name));
            foreach (var (name, value) in plan)
                if (remote.SetParameterFloat(name, value) != 0) return new(SetupStatus.Failed, type, Array.Empty<ParamChange>());
            // Writes are asynchronous: wait for Voicemeeter to apply them, then read them back.
            var changes = new List<ParamChange>();
            for (var attempt = 0; attempt < 10; attempt++)
            {
                sleep(100);
                remote.IsParametersDirty();
                changes = plan.Select(p => new ParamChange(p.Name, before[p.Name], Read(remote, p.Name))).ToList();
                if (changes.Zip(plan).All(c => c.First.After == c.Second.Value)) break;
            }
            var applied = changes.Zip(plan).All(c => c.First.After == c.Second.Value);
            return new(applied ? SetupStatus.Ready : SetupStatus.Failed, type, changes);
        }
        finally { remote.Logout(); }
    }

    /// <summary>Process names of the Voicemeeter editions (without .exe).</summary>
    private static readonly string[] ProcessNames = { "voicemeeter8x64", "voicemeeter8", "voicemeeterpro_x64", "voicemeeterpro", "voicemeeter_x64", "voicemeeter" };

    /// <summary>True when a Voicemeeter window process is running (the engine and its cables work only then).</summary>
    public static bool IsRunning()
    {
        foreach (var name in ProcessNames)
        {
            var found = System.Diagnostics.Process.GetProcessesByName(name);
            var any = found.Length > 0;
            foreach (var p in found) p.Dispose();
            if (any) return true;
        }
        return false;
    }

    /// <summary>
    /// Starts Voicemeeter when it is not running (so the relay's cables carry sound after it was closed). Nothing else is touched.
    /// Returns true when it asked Voicemeeter to start. <paramref name="running"/> is injected for tests.
    /// </summary>
    public static bool StartIfNeeded(IVoicemeeterRemote remote, int runType, bool running)
    {
        if (running || runType <= Standard) return false;
        if (remote.Login() < 0) return false;
        try { return remote.RunVoicemeeter(runType) >= 0; }
        finally { remote.Logout(); }
    }

    private static float Read(IVoicemeeterRemote remote, string name) => remote.GetParameterFloat(name, out var v) == 0 ? v : float.NaN;

    /// <summary>Which edition to start when Voicemeeter is not running: the biggest one installed (Potato, then Banana).</summary>
    public static int PreferredRunType(string folder)
    {
        if (System.IO.File.Exists(System.IO.Path.Combine(folder, "voicemeeter8x64.exe"))) return Potato;
        if (System.IO.File.Exists(System.IO.Path.Combine(folder, "voicemeeterpro_x64.exe"))) return Banana;
        return Standard;
    }
}

/// <summary>Which audio endpoints the relay pickers show: the useful Voicemeeter ones (cable 1, cable 2) and everything that is not Voicemeeter.</summary>
public static class RelayDevices
{
    public enum Kind { Other, Cable, Hidden }

    /// <summary>
    /// Pure. <paramref name="capture"/> false: playback devices, where cable 1 is "Voicemeeter Input" and cable 2 "Voicemeeter AUX Input".
    /// True: recording devices, where cable 1 is "Voicemeeter Out B1" and cable 2 "Voicemeeter Out B2".
    /// Other Voicemeeter endpoints ("Voicemeeter In 1..5", "Voicemeeter VAIO3 Input", "Voicemeeter Out A1..A5 / B3", speakers named after the VAIO driver) are Hidden.
    /// </summary>
    public static (Kind Kind, int Cable) Classify(string? name, bool capture)
    {
        if (string.IsNullOrEmpty(name)) return (Kind.Other, 0);
        var s = name.Trim();
        if (!s.Contains("Voicemeeter", StringComparison.OrdinalIgnoreCase)) return (Kind.Other, 0);
        bool Starts(string prefix) => s.StartsWith(prefix + " (", StringComparison.OrdinalIgnoreCase) || string.Equals(s, prefix, StringComparison.OrdinalIgnoreCase);
        if (!capture)
        {
            if (Starts("Voicemeeter Input")) return (Kind.Cable, 1);
            if (Starts("Voicemeeter AUX Input")) return (Kind.Cable, 2);
        }
        else
        {
            if (Starts("Voicemeeter Out B1")) return (Kind.Cable, 1);
            if (Starts("Voicemeeter Out B2")) return (Kind.Cable, 2);
        }
        return (Kind.Hidden, 0);
    }

    /// <summary>Pure: the relay picker entries. Voicemeeter cables get <paramref name="label"/>(cable number); noise is dropped; others and the ids in <paramref name="keepIds"/> keep their own name.</summary>
    public static List<(string Id, string Name)> Filter(IEnumerable<(string Id, string Name)> devices, bool capture, Func<int, string> label, ISet<string>? keepIds = null)
    {
        var result = new List<(string, string)>();
        foreach (var (id, name) in devices)
        {
            var (kind, cable) = Classify(name, capture);
            if (kind == Kind.Cable) result.Add((id, label(cable)));
            else if (kind == Kind.Other || keepIds?.Contains(id) == true) result.Add((id, name));
        }
        return result;
    }

    /// <summary>Pure: the id of the first device that is Voicemeeter cable <paramref name="cable"/>, or null.</summary>
    public static string? FindCable(IEnumerable<(string Id, string Name)> devices, bool capture, int cable) =>
        devices.Where(d => Classify(d.Name, capture) == (Kind.Cable, cable)).Select(d => d.Id).FirstOrDefault();
}

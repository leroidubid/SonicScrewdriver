namespace SonicScrewdriver.Audio;

/// <summary>
/// Finds a "silent" recording endpoint: a virtual cable output that nothing feeds. An app routed to it (per-app input device
/// of Windows) records silence while every other app keeps the real microphone. Pure: no audio is touched here.
/// </summary>
public static class SilentMic
{
    /// <summary>Candidates in order of preference: the Voicemeeter outputs that no strip is routed to by default, then VB-Cable.</summary>
    private static readonly string[] Preferred = { "Voicemeeter Out B3", "Voicemeeter Out A5" };

    /// <summary>Lower number = better. -1: never a silent endpoint (the microphones, the relay cables B1/B2, A1..A4 that carry sound).</summary>
    public static int Rank(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return -1;
        var s = name.Trim();
        for (var i = 0; i < Preferred.Length; i++)
            if (StartsWithName(s, Preferred[i])) return i;
        // VB-Cable and its A/B variants: "CABLE Output (VB-Audio Virtual Cable)", "CABLE-A Output (VB-Audio Cable A)".
        if (s.StartsWith("CABLE", StringComparison.OrdinalIgnoreCase) && s.Contains(" Output", StringComparison.OrdinalIgnoreCase)) return Preferred.Length;
        return -1;
    }

    /// <summary>The recording endpoint a playback "Input" cable is the other end of ("CABLE Input (x)" is heard on "CABLE Output (x)"); null when unknown.</summary>
    public static string? PairedOutput(string? renderName)
    {
        if (string.IsNullOrWhiteSpace(renderName)) return null;
        var s = renderName.Trim();
        var i = s.IndexOf(" Input", StringComparison.OrdinalIgnoreCase);
        if (!s.StartsWith("CABLE", StringComparison.OrdinalIgnoreCase) || i < 0) return null;
        return s[..i] + " Output" + s[(i + " Input".Length)..];
    }

    private static bool StartsWithName(string s, string name) =>
        s.StartsWith(name + " (", StringComparison.OrdinalIgnoreCase) || string.Equals(s, name, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The ordered silent candidates among the recording devices. Never one in <paramref name="inUseIds"/> (the relay's devices and the
    /// default microphone) and never the output of a cable whose input is in <paramref name="inUseRenderNames"/> (the relay sends the voice there).
    /// </summary>
    public static List<(string Id, string Name)> Candidates(IEnumerable<(string Id, string Name)> captureDevices, ISet<string> inUseIds, IEnumerable<string?> inUseRenderNames)
    {
        var busyOutputs = new HashSet<string>(
            inUseRenderNames.Select(PairedOutput).Where(n => n is not null).Select(n => n!),
            StringComparer.OrdinalIgnoreCase);
        return captureDevices
            .Where(d => Rank(d.Name) >= 0 && !inUseIds.Contains(d.Id) && !busyOutputs.Any(b => d.Name.Trim().StartsWith(b, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(d => Rank(d.Name))
            .ToList();
    }

    /// <summary>The first candidate that <paramref name="isSilent"/> accepts (measured: nothing is routed to it right now), or null.</summary>
    public static (string Id, string Name)? Pick(IEnumerable<(string Id, string Name)> candidates, Func<string, bool> isSilent)
    {
        foreach (var c in candidates)
            if (isSilent(c.Id)) return c;
        return null;
    }
}

/// <summary>
/// "Mute the microphone for chosen apps": routes each process to a silent recording endpoint and puts it back afterwards.
/// Windows applies the routing when an app opens its microphone: an app already recording has to reopen it (rejoin the call).
/// Only the routing this class made is undone: a process the user routed by hand in the meantime is left as it is.
/// </summary>
public sealed class AppMicMute
{
    private readonly IAppRouter _router;
    private readonly Dictionary<int, string?> _previous = new(); // pid -> the device it was routed to before (null: the default)
    private string? _silentId;

    public AppMicMute(IAppRouter router) => _router = router;

    public bool Muted { get; private set; }

    /// <summary>The silent endpoint in use while muted, else null.</summary>
    public string? SilentId => _silentId;

    /// <summary>Process ids currently routed to the silent endpoint by this object.</summary>
    public IReadOnlyCollection<int> Routed => _previous.Keys;

    /// <summary>
    /// Starts (or, when already muted, completes) the mute: every process of <paramref name="exes"/> not yet routed goes to
    /// <paramref name="silentId"/>. Returns how many processes were routed now. Exited processes are forgotten.
    /// </summary>
    public int Mute(IReadOnlyCollection<string> exes, string silentId, Func<string, IReadOnlyList<int>> pidsOf)
    {
        if (_silentId is not null && !string.Equals(_silentId, silentId, StringComparison.Ordinal)) Unmute(); // another endpoint: start over
        Muted = true;
        _silentId = silentId;
        var alive = new HashSet<int>();
        var routed = 0;
        foreach (var exe in exes)
            foreach (var pid in pidsOf(exe))
            {
                alive.Add(pid);
                if (_previous.ContainsKey(pid)) continue;
                var before = _router.GetDevice(pid);
                if (string.Equals(before, silentId, StringComparison.Ordinal)) { _previous[pid] = null; continue; } // already there (a crashed run left it): back to default later
                if (_router.SetDevice(pid, silentId)) { _previous[pid] = before; routed++; }
            }
        foreach (var gone in _previous.Keys.Where(p => !alive.Contains(p)).ToList()) _previous.Remove(gone);
        return routed;
    }

    /// <summary>Puts every routed process back to where it was. A process whose routing was changed by hand since is left alone.</summary>
    public void Unmute()
    {
        foreach (var (pid, before) in _previous.ToList())
            if (_silentId is null || string.Equals(_router.GetDevice(pid), _silentId, StringComparison.Ordinal))
                _router.SetDevice(pid, before);
        _previous.Clear();
        _silentId = null;
        Muted = false;
    }

    /// <summary>
    /// After a crash Windows still routes the apps to the silent endpoint (the setting is kept per app): every process of
    /// <paramref name="exes"/> routed to one of <paramref name="silentIds"/> goes back to the default microphone. Returns how many.
    /// </summary>
    public static int ReleaseStale(IAppRouter router, IReadOnlyCollection<string> exes, ISet<string> silentIds, Func<string, IReadOnlyList<int>> pidsOf)
    {
        var released = 0;
        foreach (var exe in exes)
            foreach (var pid in pidsOf(exe))
                if (router.GetDevice(pid) is { } device && silentIds.Contains(device) && router.SetDevice(pid, null)) released++;
        return released;
    }
}

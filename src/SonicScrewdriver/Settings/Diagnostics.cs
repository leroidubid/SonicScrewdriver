using System.Runtime.InteropServices;

namespace SonicScrewdriver.Settings;

/// <summary>
/// The text of "Copy diagnostic info", for a bug report: versions and on/off options only. No app name, device name or
/// path: it ends up in public issues. In English whatever the interface language, like the issues.
/// </summary>
public static class Diagnostics
{
    public static string Build(AppSettings s, Version version)
    {
        var lines = new List<string>
        {
            $"Sonic Screwdriver {version}",
            $"Windows: {Environment.OSVersion.Version} ({RuntimeInformation.OSArchitecture})",
            $".NET: {Environment.Version}",
            $"Language: {s.Language}, theme: {s.Theme}",
            $"Competitive mode: {OnOff(s.CompetitiveMode)}",
        };
        lines.AddRange(OptionToggles.All.Select(t => $"{t.Label}: {OnOff(t.Get(s))}"));
        lines.Add($"Microphone per app: {OnOff(s.AppMicMuteEnabled)}");
        lines.Add($"Device priority: {OnOff(s.DevicePriorityEnabled)}");
        lines.Add($"Now playing: {OnOff(s.NowPlayingInMixer)}");
        lines.Add($"Shortcuts: {s.Bindings.Count} media, {s.FreeHotkeys.Count} free; profiles: {s.Profiles.Count}; routing rules: {s.RoutingRules.Count}");
        return string.Join(Environment.NewLine, lines);
    }

    private static string OnOff(bool on) => on ? "on" : "off";
}

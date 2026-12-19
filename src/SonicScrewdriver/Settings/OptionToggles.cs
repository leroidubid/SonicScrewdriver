namespace SonicScrewdriver.Settings;

/// <summary>
/// The options a shortcut can switch on or off (none has a shortcut by default). Each has a stable id kept in the settings, a label
/// (English text, also the title of its card) and the way to read and flip it in <see cref="AppSettings"/>: no audio here, so it can be tested alone.
/// </summary>
public static class OptionToggles
{
    public sealed record Toggle(string Id, string Label, Func<AppSettings, bool> Get, Action<AppSettings, bool> Set);

    public static readonly IReadOnlyList<Toggle> All = new Toggle[]
    {
        new("ducking", "Automatic ducking", s => s.Ducking.Enabled, (s, on) => s.Ducking = s.Ducking with { Enabled = on }),
        new("streamer", "Streamer mode", s => s.Streamer.Enabled, (s, on) => s.Streamer = s.Streamer with { Enabled = on }),
        new("leveling", "Loudness leveling", s => s.Leveling.Enabled, (s, on) => s.Leveling = s.Leveling with { Enabled = on }),
        new("quiet", "Quiet hours", s => s.QuietHoursEnabled, (s, on) => s.QuietHoursEnabled = on),
        new("relay", "Microphone relay", s => s.MicRelayEnabled == true, (s, on) => s.MicRelayEnabled = on),
        new("osd", "On-screen messages", s => s.OsdEnabled, (s, on) => s.OsdEnabled = on),
    };

    public static Toggle? Find(string? id) => All.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Flips the option; returns its new state, or null for an unknown id.</summary>
    public static bool? Flip(AppSettings settings, string id)
    {
        if (Find(id) is not { } toggle) return null;
        var on = !toggle.Get(settings);
        toggle.Set(settings, on);
        return on;
    }
}

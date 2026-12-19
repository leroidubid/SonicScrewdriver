using SonicScrewdriver.Bindings;

namespace SonicScrewdriver.Settings;

/// <summary>
/// Loudness leveling: apps that are much louder than the rest (a video ad, a game cutscene) are lowered toward a common
/// level, never raised. <see cref="Strength"/> picks the target: 0 Gentle, 1 Normal, 2 Strong. Apps in
/// <see cref="Excluded"/> are never touched. Off by default.
/// </summary>
public sealed record LevelingSettings(bool Enabled = false, int Strength = 1, List<string>? Excluded = null)
{
    public const int MaxStrength = 2;

    [System.Text.Json.Serialization.JsonIgnore]
    public List<string> ExcludedList => Excluded ?? new List<string>();

    /// <summary>Clamps the strength, normalizes exe names, drops empty names and duplicates.</summary>
    public static LevelingSettings Sanitize(LevelingSettings? s)
    {
        s ??= new LevelingSettings();
        var seen = new HashSet<string>();
        var apps = new List<string>();
        foreach (var raw in s.ExcludedList)
        {
            var exe = Target.NormalizeExe(raw ?? "");
            if (exe.Length > 0 && seen.Add(exe)) apps.Add(exe);
        }
        return new LevelingSettings(s.Enabled, Math.Clamp(s.Strength, 0, MaxStrength), apps);
    }
}

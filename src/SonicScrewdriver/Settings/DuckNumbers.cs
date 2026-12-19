using SonicScrewdriver.Localization;

namespace SonicScrewdriver.Settings;

/// <summary>The four numbers that ducking and streamer mode share: bounds, clamping and the messages for out-of-range values.</summary>
internal static class DuckNumbers
{
    public const int MinThreshold = 1, MaxThreshold = 50, MaxAttackMs = 2000, MinReleaseMs = 200, MaxReleaseMs = 10000;

    public static (int To, int Threshold, int Attack, int Release) Clamp(int to, int threshold, int attack, int release) =>
        (Math.Clamp(to, 0, 100), Math.Clamp(threshold, MinThreshold, MaxThreshold), Math.Clamp(attack, 0, MaxAttackMs), Math.Clamp(release, MinReleaseMs, MaxReleaseMs));

    /// <summary>User-facing errors for the numbers, each starting with <paramref name="label"/>.</summary>
    public static IEnumerable<string> Check(string label, int to, int threshold, int attack, int release)
    {
        if (to is < 0 or > 100) yield return Loc.F("{0}: the level to lower to must be between 0 and 100 %.", label);
        if (threshold is < MinThreshold or > MaxThreshold) yield return Loc.F("{0}: the speaking threshold must be between {1} and {2} %.", label, MinThreshold, MaxThreshold);
        if (attack is < 0 or > MaxAttackMs) yield return Loc.F("{0}: the reaction delay must be between 0 and {1} ms.", label, MaxAttackMs);
        if (release is < MinReleaseMs or > MaxReleaseMs) yield return Loc.F("{0}: the release delay must be between {1} and {2} ms.", label, MinReleaseMs, MaxReleaseMs);
    }
}

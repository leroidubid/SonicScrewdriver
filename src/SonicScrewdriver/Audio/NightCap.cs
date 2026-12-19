using System.Globalization;
using SonicScrewdriver.Settings;

namespace SonicScrewdriver.Audio;

/// <summary>Quiet hours: decides what the master volume must be, given the clock. Pure, no audio access.</summary>
public static class NightCap
{
    private const float Tolerance = 0.004f;

    public static bool TryParseTime(string? text, out TimeSpan time)
    {
        time = default;
        if (!TimeSpan.TryParseExact(text?.Trim(), @"h\:mm", CultureInfo.InvariantCulture, out var t) &&
            !TimeSpan.TryParseExact(text?.Trim(), @"hh\:mm", CultureInfo.InvariantCulture, out t)) return false;
        if (t < TimeSpan.Zero || t >= TimeSpan.FromDays(1)) return false;
        time = t;
        return true;
    }

    /// <summary>Start is included, end is not; a window whose end is before its start crosses midnight; start = end is empty.</summary>
    public static bool IsActive(QuietWindow w, TimeSpan timeOfDay)
    {
        if (!TryParseTime(w?.Start, out var from) || !TryParseTime(w?.End, out var to) || from == to) return false;
        return from < to ? timeOfDay >= from && timeOfDay < to : timeOfDay >= from || timeOfDay < to;
    }

    /// <summary>The lowest cap (0..1) of the windows active now, or null when none is.</summary>
    public static float? CapNow(DateTime now, IReadOnlyList<QuietWindow>? windows)
    {
        float? cap = null;
        foreach (var w in windows ?? Array.Empty<QuietWindow>())
            if (w is { CapPercent: >= 1 and <= 100 } && IsActive(w, now.TimeOfDay))
                cap = Math.Min(cap ?? 1f, w.CapPercent / 100f);
        return cap;
    }

    /// <summary>The volume to set (the cap) when the master volume is above the cap now; null when nothing must be touched.</summary>
    /// <param name="extraCap">A second cap that applies now (the night light), or null.</param>
    public static float? Evaluate(DateTime now, bool enabled, IReadOnlyList<QuietWindow>? windows, float currentVolume, float? extraCap = null)
    {
        if (!enabled) return null;
        var cap = CapNow(now, windows);
        if (extraCap is { } e) cap = Math.Min(cap ?? 1f, e);
        return cap is { } c && currentVolume > c + Tolerance ? c : null;
    }

    /// <summary>Valid times written as HH:mm, cap clamped to 1-100 %; invalid or empty windows are dropped.</summary>
    internal static List<QuietWindow> Sanitize(List<QuietWindow>? windows)
    {
        var result = new List<QuietWindow>();
        foreach (var w in windows ?? new List<QuietWindow>())
            if (TryParseTime(w?.Start, out var from) && TryParseTime(w?.End, out var to) && from != to)
                result.Add(new QuietWindow(from.ToString(@"hh\:mm"), to.ToString(@"hh\:mm"), Math.Clamp(w!.CapPercent, 1, 100)));
        return result;
    }
}

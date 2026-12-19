using SonicScrewdriver.Settings;

namespace SonicScrewdriver.Audio;

/// <summary>The gain computation of loudness leveling, free of any audio so it can be tested alone.</summary>
public static class LevelingMath
{
    /// <summary>The loudest the leveled apps may get (peak level, 0..1) for Gentle, Normal and Strong.</summary>
    private static readonly float[] Targets = { 0.55f, 0.38f, 0.22f };

    /// <summary>An app is never lowered below this fraction of the level the user set (about -14 dB).</summary>
    public const float Floor = 0.2f;

    /// <summary>Lowering starts below this factor and stops above <see cref="LeaveAbove"/> (hysteresis: no flapping).</summary>
    public const float EnterBelow = 0.92f, LeaveAbove = 0.97f;

    /// <summary>The smoothed level climbs with this time constant (ms): a loud sound is cut within about a second.</summary>
    public const float AttackMs = 300f;

    /// <summary>The smoothed level falls with this time constant (ms): the app comes back slowly.</summary>
    public const float ReleaseMs = 7000f;

    public static float TargetFor(int strength) => Targets[Math.Clamp(strength, 0, Targets.Length - 1)];

    /// <summary>One step of the smoothed level: fast up, slow down.</summary>
    public static float Smooth(float previous, float sample, float dtMs)
    {
        if (dtMs <= 0) return previous;
        var tau = sample > previous ? AttackMs : ReleaseMs;
        return previous + (sample - previous) * (1f - MathF.Exp(-dtMs / tau));
    }

    /// <summary>The fraction (0..1, never above 1: quiet apps are not boosted) of the user's level an app should play at.</summary>
    public static float Factor(float level, float target)
    {
        if (!(level > target) || level <= 0f) return 1f;
        return Math.Clamp(target / level, Floor, 1f);
    }

    /// <summary>The peak the app would have at the level the user set, from the peak measured at its current (lowered) level.</summary>
    public static float LevelAtOriginal(float peak, float original, float current)
    {
        if (!(peak > 0f)) return 0f;
        return Math.Min(peak * original / Math.Max(current, 0.05f), 4f);
    }
}

/// <summary>
/// Lowers the apps that are much louder than a target level and gives them back slowly. It reads each app's peak
/// level, keeps a smoothed level per app (<see cref="LevelingMath"/>) and lowers the app through the shared
/// <see cref="DuckLedger"/>, so the user's own level is remembered and always comes back (also with ducking or streamer
/// mode lowering the same app). A slider the user moves while an app is lowered is respected: the engine starts again from
/// the new level. Driven by <see cref="Tick"/> from a timer that runs only while leveling is on.
/// </summary>
public sealed class LoudnessLeveler
{
    private const float Step = 0.03f; // smallest change of factor worth a volume write
    private const long GraceMs = 10_000; // after the user moves a slider the app is left alone this long, then leveled from the new level

    private readonly IAudioSessionService _audio;
    private readonly Func<LevelingSettings> _settings;
    private readonly DuckLedger _ledger;
    private readonly Func<bool>? _blocked;
    private readonly Dictionary<string, float> _smoothed = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, float> _applied = new(StringComparer.OrdinalIgnoreCase); // factor last given to each lowered app
    private readonly Dictionary<string, long> _graceUntil = new(StringComparer.OrdinalIgnoreCase);
    private long? _last;

    public LoudnessLeveler(IAudioSessionService audio, Func<LevelingSettings> settings, DuckLedger? ledger = null, Func<bool>? blocked = null)
    {
        _audio = audio;
        _settings = settings;
        _ledger = ledger ?? new DuckLedger(audio);
        _blocked = blocked;
    }

    /// <summary>Apps lowered by this engine right now, with the level they come back to (for tests and diagnostics).</summary>
    public IReadOnlyDictionary<string, float> Originals => _ledger.OriginalsOf(this);

    /// <summary>One look at the levels at time <paramref name="nowMs"/> (any steady clock, in milliseconds).</summary>
    public void Tick(long nowMs)
    {
        var cfg = _settings();
        if (_blocked?.Invoke() == true || !cfg.Enabled) { Restore(); return; }
        var dt = _last is { } l ? nowMs - l : 0;
        _last = nowMs;
        var target = LevelingMath.TargetFor(cfg.Strength);
        var excluded = cfg.ExcludedList.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var originals = _ledger.OriginalsOf(this);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var app in _audio.GetApps())
        {
            var exe = app.ExeName;
            seen.Add(exe);
            if (excluded.Contains(exe)) { Forget(exe); continue; }
            var held = _applied.ContainsKey(exe);
            if (held)
            {
                // Another engine let go because the user moved the slider, or the user moved it just now: take the new level as ours.
                if (!_ledger.Holds(this, exe)) { _applied.Remove(exe); held = false; }
                else if (_ledger.UserMoved(exe, app.Volume)) { _ledger.Drop(exe); _applied.Remove(exe); held = false; _graceUntil[exe] = nowMs + GraceMs; }
            }
            if (_graceUntil.TryGetValue(exe, out var until)) { if (nowMs < until) { _smoothed.Remove(exe); continue; } _graceUntil.Remove(exe); }
            if (app.Muted || _audio.GetPeak(exe) is not { } peak) continue;
            var original = held && originals.TryGetValue(exe, out var o) ? o : app.Volume;
            var level = LevelingMath.LevelAtOriginal(peak, original, app.Volume);
            var smooth = _smoothed.TryGetValue(exe, out var prev) ? LevelingMath.Smooth(prev, level, dt) : level;
            _smoothed[exe] = smooth;
            var factor = LevelingMath.Factor(smooth, target);

            if (!held)
            {
                if (factor >= LevelingMath.EnterBelow || app.Volume <= 0f) continue;
                if (_ledger.Lower(this, exe, factor)) _applied[exe] = factor;
            }
            else if (factor >= LevelingMath.LeaveAbove) { _ledger.Release(this, exe); _applied.Remove(exe); }
            else if (Math.Abs(factor - _applied[exe]) >= Step && _ledger.Lower(this, exe, factor)) _applied[exe] = factor;
        }

        foreach (var exe in _smoothed.Keys.Where(k => !seen.Contains(k)).ToList()) Forget(exe); // the app quit
    }

    private void Forget(string exe)
    {
        if (_applied.Remove(exe)) _ledger.Release(this, exe);
        _smoothed.Remove(exe);
        _graceUntil.Remove(exe);
    }

    /// <summary>Gives every lowered app back its level at once (leveling turned off, competitive mode, exit).</summary>
    public void Restore()
    {
        foreach (var exe in _applied.Keys.ToList()) _ledger.Release(this, exe);
        _applied.Clear();
        _smoothed.Clear();
        _graceUntil.Clear();
        _ledger.RetryPending();
        _last = null;
    }
}

using SonicScrewdriver.Audio;
using SonicScrewdriver.Settings;
using SonicScrewdriver.Tests.Actions;

namespace SonicScrewdriver.Tests.Audio;

public class LevelingTests
{
    [Fact]
    public void Factor_only_lowers_and_never_below_the_floor()
    {
        Assert.Equal(1f, LevelingMath.Factor(0.2f, 0.38f));          // quiet app: not boosted
        Assert.Equal(1f, LevelingMath.Factor(0.38f, 0.38f));
        Assert.Equal(0.5f, LevelingMath.Factor(0.76f, 0.38f), 3);
        Assert.Equal(LevelingMath.Floor, LevelingMath.Factor(4f, 0.38f));
        Assert.Equal(1f, LevelingMath.Factor(0f, 0.38f));
        Assert.Equal(1f, LevelingMath.Factor(float.NaN, 0.38f));
    }

    [Fact]
    public void Strength_picks_a_lower_target_when_stronger_and_clamps()
    {
        Assert.True(LevelingMath.TargetFor(0) > LevelingMath.TargetFor(1));
        Assert.True(LevelingMath.TargetFor(1) > LevelingMath.TargetFor(2));
        Assert.Equal(LevelingMath.TargetFor(2), LevelingMath.TargetFor(9));
        Assert.Equal(LevelingMath.TargetFor(0), LevelingMath.TargetFor(-3));
    }

    [Fact]
    public void Smoothing_rises_fast_and_falls_slowly()
    {
        var up = LevelingMath.Smooth(0f, 1f, 1000);
        var down = 1f - LevelingMath.Smooth(1f, 0f, 1000);
        Assert.True(up > 0.9f);
        Assert.True(down < 0.2f);
        Assert.Equal(0.4f, LevelingMath.Smooth(0.4f, 1f, 0));
    }

    [Fact]
    public void Level_is_measured_back_at_the_users_volume()
    {
        Assert.Equal(0.8f, LevelingMath.LevelAtOriginal(0.4f, 1f, 0.5f), 3);   // lowered to half: peak 0.4 means 0.8 at full
        Assert.Equal(0f, LevelingMath.LevelAtOriginal(0f, 1f, 0.5f));
        Assert.True(LevelingMath.LevelAtOriginal(0.5f, 1f, 0f) <= 4f);          // no division by zero
    }

    [Fact]
    public void Settings_are_sanitized()
    {
        var s = LevelingSettings.Sanitize(new LevelingSettings(true, 9, new() { " Chrome ", "chrome.exe", "", "game.exe" }));
        Assert.Equal(LevelingSettings.MaxStrength, s.Strength);
        Assert.Equal(new[] { "chrome.exe", "game.exe" }, s.ExcludedList);
        Assert.False(LevelingSettings.Sanitize(null).Enabled);
        Assert.Equal(0, LevelingSettings.Sanitize(new LevelingSettings(false, -4)).Strength);
    }

    private sealed class Rig
    {
        public readonly FakeAudio Audio = new();
        public LevelingSettings Cfg = new(true, 1);
        public bool Blocked;
        public readonly LoudnessLeveler Leveler;
        public Rig()
        {
            Audio.Apps["ad.exe"] = (0.8f, false);
            Audio.Apps["music.exe"] = (0.8f, false);
            Leveler = new LoudnessLeveler(Audio, () => Cfg, new DuckLedger(Audio), () => Blocked);
        }
        // Peaks follow the volume like a real session meter: source level times the session volume.
        public void Run(long fromMs, long toMs, float adSource, float musicSource)
        {
            for (var t = fromMs; t <= toMs; t += 250)
            {
                Audio.Peaks["ad.exe"] = adSource * Audio.Apps["ad.exe"].Vol;
                Audio.Peaks["music.exe"] = musicSource * Audio.Apps["music.exe"].Vol;
                Leveler.Tick(t);
            }
        }
    }

    [Fact]
    public void A_loud_app_is_lowered_and_a_quiet_one_is_left_alone()
    {
        var r = new Rig();
        r.Run(0, 4000, adSource: 1f, musicSource: 0.3f);
        Assert.True(r.Audio.Apps["ad.exe"].Vol < 0.6f);
        Assert.True(r.Audio.Apps["ad.exe"].Vol >= 0.8f * LevelingMath.Floor - 0.001f);
        Assert.Equal(0.8f, r.Audio.Apps["music.exe"].Vol);
        Assert.DoesNotContain(r.Audio.SetCalls, c => c.Exe == "music.exe");
        Assert.All(r.Audio.SetCalls, c => Assert.True(c.Vol <= 0.8f + 1e-4f)); // never boosted
    }

    [Fact]
    public void The_level_settles_instead_of_chasing_itself()
    {
        var r = new Rig();
        r.Run(0, 20000, 1f, 0.3f);
        var n = r.Audio.SetCalls.Count;
        r.Run(20250, 30000, 1f, 0.3f);
        Assert.True(r.Audio.SetCalls.Count - n <= 2);
    }

    [Fact]
    public void Level_comes_back_exactly_when_the_app_gets_quiet_and_when_disabled()
    {
        var r = new Rig();
        r.Run(0, 4000, 1f, 0.3f);
        Assert.True(r.Audio.Apps["ad.exe"].Vol < 0.8f);
        r.Run(4250, 60000, 0.05f, 0.3f);
        Assert.Equal(0.8f, r.Audio.Apps["ad.exe"].Vol, 4);
        r.Run(60250, 64000, 1f, 0.3f);
        Assert.True(r.Audio.Apps["ad.exe"].Vol < 0.8f);
        r.Cfg = new LevelingSettings(false, 1);
        r.Leveler.Tick(65000);
        Assert.Equal(0.8f, r.Audio.Apps["ad.exe"].Vol, 4);
        Assert.Empty(r.Leveler.Originals);
    }

    [Fact]
    public void Competitive_mode_restores_and_touches_nothing()
    {
        var r = new Rig();
        r.Run(0, 4000, 1f, 0.3f);
        r.Blocked = true;
        r.Leveler.Tick(4250);
        Assert.Equal(0.8f, r.Audio.Apps["ad.exe"].Vol, 4);
        var n = r.Audio.SetCalls.Count;
        r.Run(4500, 8000, 1f, 0.3f);
        Assert.Equal(n, r.Audio.SetCalls.Count);
    }

    [Fact]
    public void Excluded_apps_are_never_touched_and_come_back_if_excluded_while_lowered()
    {
        var r = new Rig { Cfg = new LevelingSettings(true, 1, new() { "ad.exe" }) };
        r.Run(0, 4000, 1f, 0.3f);
        Assert.Equal(0.8f, r.Audio.Apps["ad.exe"].Vol);
        r.Cfg = new LevelingSettings(true, 1);
        r.Run(4250, 8000, 1f, 0.3f);
        Assert.True(r.Audio.Apps["ad.exe"].Vol < 0.8f);
        r.Cfg = new LevelingSettings(true, 1, new() { "ad.exe" });
        r.Run(8250, 8500, 1f, 0.3f);
        Assert.Equal(0.8f, r.Audio.Apps["ad.exe"].Vol, 4);
    }

    [Fact]
    public void A_slider_the_user_moves_is_respected()
    {
        var r = new Rig();
        r.Run(0, 4000, 1f, 0.3f);
        r.Audio.Apps["ad.exe"] = (0.9f, false);               // the user pulls the slider up
        r.Leveler.Tick(4250);
        Assert.Equal(0.9f, r.Audio.Apps["ad.exe"].Vol, 3);    // not fought on the spot
        r.Run(4500, 9000, 1f, 0.3f);
        Assert.Equal(0.9f, r.Audio.Apps["ad.exe"].Vol, 3);    // nor during the grace time
        r.Run(15000, 19000, 1f, 0.3f);
        Assert.True(r.Audio.Apps["ad.exe"].Vol < 0.9f);       // then leveled again from the new level
        r.Audio.Apps["ad.exe"] = (0.9f, false);
        r.Leveler.Tick(19250);
        r.Cfg = new LevelingSettings(false, 1);
        r.Leveler.Tick(4500);
        Assert.Equal(0.9f, r.Audio.Apps["ad.exe"].Vol, 3);    // and kept when leveling stops
    }

    [Fact]
    public void An_app_that_quits_is_forgotten()
    {
        var r = new Rig();
        r.Run(0, 4000, 1f, 0.3f);
        r.Audio.Apps.Remove("ad.exe");
        r.Leveler.Tick(4250);
        r.Audio.Apps["ad.exe"] = (0.5f, false);               // comes back later at its own level
        r.Audio.Peaks["ad.exe"] = 0.01f;
        r.Leveler.Tick(4500);
        Assert.Equal(0.5f, r.Audio.Apps["ad.exe"].Vol);
    }
}

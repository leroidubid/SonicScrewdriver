using SonicScrewdriver.Settings;

namespace SonicScrewdriver.Tests.Settings;

public class OptionTogglesTests
{
    [Fact]
    public void Flip_switches_each_option_and_reports_the_new_state()
    {
        var s = AppSettings.CreateDefault();
        foreach (var toggle in OptionToggles.All)
        {
            var before = toggle.Get(s);
            Assert.Equal(!before, OptionToggles.Flip(s, toggle.Id));
            Assert.Equal(!before, toggle.Get(s));
            Assert.Equal(before, OptionToggles.Flip(s, toggle.Id)); // and back
        }
        Assert.Null(OptionToggles.Flip(s, "nope"));
    }

    [Fact]
    public void No_option_has_a_shortcut_by_default_and_unknown_or_duplicate_chords_are_dropped()
    {
        Assert.Empty(AppSettings.CreateDefault().ToggleHotkeys);
        var s = AppSettings.CreateDefault();
        s.ToggleHotkeys = new() { ["ducking"] = "Ctrl+Alt+F1", ["streamer"] = "Ctrl+Alt+F1", ["unknown"] = "Ctrl+Alt+F2", ["osd"] = "F5" };
        var n = SettingsStore.Normalize(s);
        Assert.Equal(new[] { "ducking" }, n.ToggleHotkeys.Keys.ToArray()); // duplicate and unknown id dropped, "F5" has no modifier
        Assert.Equal("Ctrl+Alt+F1", n.ToggleHotkeys["ducking"]);
    }
}

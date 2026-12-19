using SonicScrewdriver.Settings;

namespace SonicScrewdriver.Tests.Settings;

public class OsdSettingsTests
{
    [Fact]
    public void Defaults_show_messages_for_one_and_a_half_seconds()
    {
        var s = new AppSettings();
        Assert.True(s.OsdEnabled);
        Assert.Equal(1.5, s.OsdSeconds);
    }

    [Theory]
    [InlineData(0.0, 0.5)]
    [InlineData(-3.0, 0.5)]
    [InlineData(4.0, 4.0)]
    [InlineData(999.0, 30.0)]
    [InlineData(double.NaN, 1.5)]
    public void The_duration_is_kept_within_bounds(double given, double expected)
    {
        var s = SettingsStore.Normalize(new AppSettings { OsdSeconds = given });
        Assert.Equal(expected, s.OsdSeconds);
    }
}

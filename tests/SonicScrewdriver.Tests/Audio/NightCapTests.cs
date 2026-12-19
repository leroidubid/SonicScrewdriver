using SonicScrewdriver.Audio;
using SonicScrewdriver.Settings;

namespace SonicScrewdriver.Tests.Audio;

public class NightCapTests
{
    private static DateTime At(string hhmm) => new DateTime(2026, 1, 5).Add(TimeSpan.Parse(hhmm));
    private static readonly QuietWindow Night = new("23:00", "07:00", 30);
    private static readonly QuietWindow[] One = { Night };

    [Theory]
    [InlineData("23:00", true)]   // start included
    [InlineData("23:59", true)]
    [InlineData("00:00", true)]   // across midnight
    [InlineData("06:59", true)]
    [InlineData("07:00", false)]  // end excluded
    [InlineData("12:00", false)]
    [InlineData("22:59", false)]
    public void Window_crossing_midnight(string time, bool active) =>
        Assert.Equal(active ? 0.3f : null, NightCap.CapNow(At(time), One));

    [Fact]
    public void Same_day_window()
    {
        var w = new[] { new QuietWindow("13:00", "15:00", 50) };
        Assert.Null(NightCap.CapNow(At("12:59"), w));
        Assert.Equal(0.5f, NightCap.CapNow(At("13:00"), w));
        Assert.Null(NightCap.CapNow(At("15:00"), w));
    }

    [Fact]
    public void Empty_or_invalid_windows_never_apply()
    {
        Assert.Null(NightCap.CapNow(At("10:00"), new[] { new QuietWindow("10:00", "10:00", 20), new QuietWindow("xx", "07:00", 20) }));
        Assert.Null(NightCap.CapNow(At("10:00"), null));
    }

    [Fact]
    public void Overlapping_windows_use_the_lowest_cap()
    {
        var w = new[] { Night, new QuietWindow("01:00", "03:00", 10) };
        Assert.Equal(0.1f, NightCap.CapNow(At("02:00"), w));
        Assert.Equal(0.3f, NightCap.CapNow(At("05:00"), w));
    }

    [Fact]
    public void Evaluate_lowers_only_when_above_the_cap_inside_a_window()
    {
        Assert.Equal(0.3f, NightCap.Evaluate(At("23:30"), true, One, 0.8f));
        Assert.Null(NightCap.Evaluate(At("23:30"), true, One, 0.3f));
        Assert.Null(NightCap.Evaluate(At("23:30"), true, One, 0.1f));
        Assert.Null(NightCap.Evaluate(At("12:00"), true, One, 0.9f));   // outside: untouched
        Assert.Null(NightCap.Evaluate(At("23:30"), false, One, 0.9f));  // disabled
        Assert.Null(NightCap.Evaluate(At("23:30"), true, Array.Empty<QuietWindow>(), 0.9f));
    }

    [Fact]
    public void Sanitize_normalizes_clamps_and_drops_bad_windows()
    {
        var r = NightCap.Sanitize(new() { new(" 9:05", "7:00", 500), new("10:00", "10:00", 20), new("bad", "07:00", 20) });
        Assert.Equal(new QuietWindow("09:05", "07:00", 100), Assert.Single(r));
    }

    [Fact]
    public void Validate_reports_bad_rows()
    {
        var s = AppSettings.CreateDefault();
        s.QuietHours = new() { new("25:00", "07:00", 30), new("08:00", "08:00", 30), new("22:00", "06:00", 0), Night };
        Assert.Equal(3, s.Validate().Count);
    }
}

public class NightCapExtraTests
{
    [Fact]
    public void Extra_cap_applies_outside_windows_and_combines_with_them()
    {
        var noon = new DateTime(2026, 1, 5, 12, 0, 0);
        Assert.Equal(0.4f, NightCap.Evaluate(noon, true, null, 0.9f, 0.4f));
        Assert.Null(NightCap.Evaluate(noon, true, null, 0.3f, 0.4f));
        Assert.Null(NightCap.Evaluate(noon, false, null, 0.9f, 0.4f));
        Assert.Equal(0.2f, NightCap.Evaluate(new DateTime(2026, 1, 5, 23, 30, 0), true, new[] { new QuietWindow("23:00", "07:00", 20) }, 0.9f, 0.4f));
    }
}

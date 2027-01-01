using SonicScrewdriver.Settings;

namespace SonicScrewdriver.Tests.Settings;

public class DiagnosticsTests
{
    [Fact]
    public void Holds_versions_and_options_but_no_app_or_device_name()
    {
        var settings = AppSettings.CreateDefault();
        settings.HiddenApps.Add("secret.exe");
        settings.MicGateSourceName = "My Headset";
        var text = Diagnostics.Build(settings, new Version(2, 3, 4));
        Assert.Contains("Sonic Screwdriver 2.3.4", text);
        Assert.Contains("Automatic ducking: off", text);
        Assert.DoesNotContain("secret", text);
        Assert.DoesNotContain("Headset", text);
    }
}

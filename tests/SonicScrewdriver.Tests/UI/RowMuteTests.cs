using SonicScrewdriver.Audio;
using SonicScrewdriver.Tests.Actions;
using SonicScrewdriver.UI;

namespace SonicScrewdriver.Tests.UI;

public class RowMuteTests
{
    [Fact]
    public void The_mute_key_flips_an_app_or_output_row_and_nothing_else()
    {
        var audio = new FakeAudio();
        audio.Apps["spotify.exe"] = (0.5f, false);
        var app = new AppVolumeViewModel(audio, "dev", new AudioApp("spotify.exe", "Spotify", 1, 0.5f, false));
        var device = new DeviceViewModel(audio, new AudioDevice("dev", "Speakers", true, 0.5f, false, Array.Empty<AudioApp>()));
        Assert.True(FlyoutWindow.ToggleRowMute(app));
        Assert.True(FlyoutWindow.ToggleRowMute(device));
        Assert.True(audio.Apps["spotify.exe"].Muted);
        Assert.True(audio.MasterMuted);
        Assert.False(FlyoutWindow.ToggleRowMute("a text"));
    }
}

using SonicScrewdriver.Audio;
using SonicScrewdriver.Tests.Actions;

namespace SonicScrewdriver.Tests.Audio;

public class MuteOthersTests
{
    private static FakeAudio Audio()
    {
        var a = new FakeAudio();
        a.Apps["a.exe"] = (0.7f, false);
        a.Apps["b.exe"] = (0.4f, false);
        return a;
    }

    [Fact]
    public void Mute_everything_after_mute_others_mutes_the_kept_app_then_restores_all()
    {
        var audio = Audio();
        var m = new MuteAll(audio);
        Assert.True(m.Toggle("A.EXE"));
        Assert.True(m.Solo);
        Assert.False(audio.Apps["a.exe"].Muted);
        Assert.True(audio.Apps["b.exe"].Muted);
        Assert.True(m.Toggle());
        Assert.False(m.Solo);
        Assert.True(audio.Apps["a.exe"].Muted);
        Assert.False(m.Toggle());
        Assert.All(audio.Apps.Values, v => Assert.False(v.Muted));
    }

    [Fact]
    public void An_app_that_quit_while_muted_is_unmuted_when_it_comes_back()
    {
        var audio = Audio();
        var now = 0L;
        var m = new MuteAll(audio, () => now);
        m.Toggle();
        audio.Apps.Remove("b.exe");
        m.Toggle();
        Assert.True(m.HasWaiting);
        audio.Apps["b.exe"] = (0.4f, true); // Windows remembered the mute
        m.RetryPending();
        Assert.False(audio.Apps["b.exe"].Muted);
        Assert.False(m.HasWaiting);
    }

    [Fact]
    public void An_app_that_came_back_during_a_second_mute_is_unmuted_by_its_restore()
    {
        var audio = Audio();
        var m = new MuteAll(audio);
        m.Toggle();
        audio.Apps.Remove("b.exe");
        m.Toggle();
        m.Toggle();
        audio.Apps["b.exe"] = (0.4f, true);
        m.Toggle();
        Assert.False(audio.Apps["b.exe"].Muted);
        Assert.False(m.HasWaiting);
    }

    [Fact]
    public void Muting_again_before_it_came_back_still_restores_it_unmuted_and_the_wait_ends()
    {
        var audio = Audio();
        var now = 0L;
        var m = new MuteAll(audio, () => now);
        m.Toggle();
        audio.Apps.Remove("b.exe");
        m.Toggle();
        audio.Apps["b.exe"] = (0.4f, true);
        m.Toggle();
        m.Toggle();
        Assert.False(audio.Apps["b.exe"].Muted);

        m.Toggle();
        audio.Apps.Remove("b.exe");
        m.Toggle();
        now = DuckLedger.WaitMs + 1;
        m.RetryPending();
        Assert.False(m.HasWaiting);
    }
}

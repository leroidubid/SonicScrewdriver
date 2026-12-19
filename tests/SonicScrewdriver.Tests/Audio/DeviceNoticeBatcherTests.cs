using SonicScrewdriver.Audio;
using Xunit;

namespace SonicScrewdriver.Tests.Audio;

public class DeviceNoticeBatcherTests
{
    private static readonly DeviceInfo Speakers = new("Speakers", NoticeFlow.Output);
    private static readonly DeviceInfo Headset = new("Headset", NoticeFlow.Output);
    private static readonly DeviceInfo Mic = new("USB Mic", NoticeFlow.Input);

    private static DeviceNoticeBatcher Make()
    {
        var b = new DeviceNoticeBatcher();
        b.Seed(new Dictionary<string, DeviceInfo> { ["spk"] = Speakers, ["mic"] = Mic },
               new Dictionary<NoticeFlow, string> { [NoticeFlow.Output] = "spk", [NoticeFlow.Input] = "mic" });
        return b;
    }

    private static DeviceInfo? Resolve(string id) => id == "hs" ? Headset : null;

    [Fact]
    public void Plugged_device_is_reported_once()
    {
        var b = Make();
        b.DeviceState("hs", true);
        b.DeviceState("hs", true);
        Assert.Equal(new DeviceNotice(NoticeKind.Connected, NoticeFlow.Output, "Headset"), b.Flush(Resolve));
        b.DeviceState("hs", true);
        Assert.Null(b.Flush(Resolve)); // already known
    }

    [Fact]
    public void Removed_device_uses_the_remembered_name()
    {
        var b = Make();
        b.DeviceState("mic", false);
        Assert.Equal(new DeviceNotice(NoticeKind.Removed, NoticeFlow.Input, "USB Mic"), b.Flush(_ => null));
        b.DeviceState("mic", false);
        Assert.Null(b.Flush(_ => null)); // already gone
    }

    [Fact]
    public void Unplug_and_replug_in_one_burst_is_silent()
    {
        var b = Make();
        b.DeviceState("spk", false);
        b.DeviceState("spk", true);
        Assert.Null(b.Flush(_ => Speakers));
    }

    [Fact]
    public void Unknown_or_inactive_device_is_ignored()
    {
        var b = Make();
        b.DeviceState("ghost", true);
        b.DeviceState("ghost2", false);
        Assert.Null(b.Flush(_ => null));
    }

    [Fact]
    public void Default_change_is_reported_once_and_same_default_is_silent()
    {
        var b = Make();
        b.DefaultChanged(NoticeFlow.Output, "hs", self: false);
        b.DeviceState("hs", true);
        // the connection wins in the same burst: one message
        Assert.Equal(NoticeKind.Connected, b.Flush(Resolve)!.Kind);
        b.DefaultChanged(NoticeFlow.Output, "hs", self: false);
        Assert.Null(b.Flush(Resolve)); // not a change
        b.DefaultChanged(NoticeFlow.Output, "spk", self: false);
        Assert.Equal(new DeviceNotice(NoticeKind.DefaultChanged, NoticeFlow.Output, "Speakers"), b.Flush(Resolve));
    }

    [Fact]
    public void Switch_made_by_the_app_is_silent_but_remembered()
    {
        var b = Make();
        b.DeviceState("hs", true);
        b.Flush(Resolve);
        b.DefaultChanged(NoticeFlow.Output, "hs", self: true);
        Assert.Null(b.Flush(Resolve));
        b.DefaultChanged(NoticeFlow.Output, "hs", self: false);
        Assert.Null(b.Flush(Resolve)); // the app's switch already moved it
    }

    [Fact]
    public void One_notice_per_burst_removal_first()
    {
        var b = Make();
        b.DeviceState("hs", true);
        b.DeviceState("mic", false);
        b.DefaultChanged(NoticeFlow.Output, "hs", self: false);
        Assert.Equal(NoticeKind.Removed, b.Flush(Resolve)!.Kind);
        Assert.False(b.HasPending);
    }

    [Fact]
    public void Texts_differ_per_kind_and_flow()
    {
        var all = new[] { NoticeKind.Connected, NoticeKind.Removed, NoticeKind.DefaultChanged }
            .SelectMany(k => new[] { NoticeFlow.Output, NoticeFlow.Input }.Select(f => DeviceNoticeBatcher.Detail(new DeviceNotice(k, f, "x"))))
            .ToList();
        Assert.Equal(6, all.Distinct().Count());
    }
}

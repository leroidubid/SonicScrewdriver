using SonicScrewdriver.Audio;
using SonicScrewdriver.Settings;

namespace SonicScrewdriver.Tests.Audio;

public class AppMicMuteTests
{
    private sealed class FakeRouter : IAppRouter
    {
        public Dictionary<int, string?> Routes { get; } = new();
        public string? GetDevice(int pid) => Routes.TryGetValue(pid, out var d) ? d : null;
        public bool SetDevice(int pid, string? device) { Routes[pid] = device; return true; }
    }

    private static readonly Dictionary<string, int[]> Running = new() { ["discord.exe"] = new[] { 10, 11 }, ["teams.exe"] = new[] { 20 } };
    private static IReadOnlyList<int> Pids(string exe) => Running.TryGetValue(exe, out var p) ? p : Array.Empty<int>();

    [Fact]
    public void Mute_routes_every_process_of_the_chosen_apps_and_only_those()
    {
        var r = new FakeRouter();
        var m = new AppMicMute(r);
        Assert.Equal(2, m.Mute(new[] { "discord.exe" }, "silent", Pids));
        Assert.True(m.Muted);
        Assert.Equal("silent", r.Routes[10]);
        Assert.Equal("silent", r.Routes[11]);
        Assert.False(r.Routes.ContainsKey(20));
    }

    [Fact]
    public void Unmute_puts_back_the_default_or_the_previous_choice()
    {
        var r = new FakeRouter();
        r.Routes[11] = "headset"; // routed by hand before
        var m = new AppMicMute(r);
        m.Mute(new[] { "discord.exe" }, "silent", Pids);
        m.Unmute();
        Assert.False(m.Muted);
        Assert.Null(r.Routes[10]);
        Assert.Equal("headset", r.Routes[11]);
    }

    [Fact]
    public void Unmute_leaves_a_process_the_user_rerouted_meanwhile()
    {
        var r = new FakeRouter();
        var m = new AppMicMute(r);
        m.Mute(new[] { "discord.exe" }, "silent", Pids);
        r.Routes[10] = "usb-mic";
        m.Unmute();
        Assert.Equal("usb-mic", r.Routes[10]);
        Assert.Null(r.Routes[11]);
    }

    [Fact]
    public void A_process_that_starts_later_is_routed_on_the_next_pass_and_a_routed_one_is_not_touched_twice()
    {
        var r = new FakeRouter();
        var m = new AppMicMute(r);
        var pids = new Dictionary<string, int[]> { ["discord.exe"] = new[] { 10 } };
        IReadOnlyList<int> Of(string e) => pids.TryGetValue(e, out var p) ? p : Array.Empty<int>();
        Assert.Equal(1, m.Mute(new[] { "discord.exe" }, "silent", Of));
        Assert.Equal(0, m.Mute(new[] { "discord.exe" }, "silent", Of));
        pids["discord.exe"] = new[] { 10, 12 };
        Assert.Equal(1, m.Mute(new[] { "discord.exe" }, "silent", Of));
        Assert.Equal("silent", r.Routes[12]);
    }

    [Fact]
    public void An_exited_process_is_forgotten_so_a_reused_id_is_not_restored_by_mistake()
    {
        var r = new FakeRouter();
        var m = new AppMicMute(r);
        var pids = new Dictionary<string, int[]> { ["discord.exe"] = new[] { 10 } };
        IReadOnlyList<int> Of(string e) => pids.TryGetValue(e, out var p) ? p : Array.Empty<int>();
        m.Mute(new[] { "discord.exe" }, "silent", Of);
        pids["discord.exe"] = Array.Empty<int>();
        m.Mute(new[] { "discord.exe" }, "silent", Of);
        Assert.Empty(m.Routed);
    }

    [Fact]
    public void Another_silent_endpoint_starts_over_after_putting_back_the_first()
    {
        var r = new FakeRouter();
        var m = new AppMicMute(r);
        m.Mute(new[] { "discord.exe" }, "silent-1", Pids);
        m.Mute(new[] { "discord.exe" }, "silent-2", Pids);
        Assert.Equal("silent-2", r.Routes[10]);
        m.Unmute();
        Assert.Null(r.Routes[10]);
    }

    [Fact]
    public void Unmute_when_nothing_was_muted_does_nothing()
    {
        var r = new FakeRouter();
        new AppMicMute(r).Unmute();
        Assert.Empty(r.Routes);
    }

    [Fact]
    public void A_failed_route_is_not_remembered_so_it_is_tried_again()
    {
        var calls = 0;
        var router = new FailOnce(() => calls++);
        var m = new AppMicMute(router);
        Assert.Equal(0, m.Mute(new[] { "teams.exe" }, "silent", Pids));
        Assert.Equal(1, m.Mute(new[] { "teams.exe" }, "silent", Pids));
    }

    private sealed class FailOnce(Action onCall) : IAppRouter
    {
        private bool _failed;
        public string? GetDevice(int pid) => null;
        public bool SetDevice(int pid, string? device) { onCall(); if (_failed) return true; _failed = true; return false; }
    }

    [Fact]
    public void ReleaseStale_resets_only_apps_routed_to_a_silent_endpoint()
    {
        var r = new FakeRouter();
        r.Routes[10] = "silent";
        r.Routes[11] = "usb-mic";
        r.Routes[20] = "silent"; // not a chosen app
        var n = AppMicMute.ReleaseStale(r, new[] { "discord.exe" }, new HashSet<string> { "silent" }, Pids);
        Assert.Equal(1, n);
        Assert.Null(r.Routes[10]);
        Assert.Equal("usb-mic", r.Routes[11]);
        Assert.Equal("silent", r.Routes[20]);
    }

    private static readonly (string Id, string Name)[] Pc =
    {
        ("mic", "Microphone (Razer BlackShark V2 HS 2.4)"),
        ("a1", "Voicemeeter Out A1 (VB-Audio Voicemeeter VAIO)"),
        ("a5", "Voicemeeter Out A5 (VB-Audio Voicemeeter VAIO)"),
        ("b1", "Voicemeeter Out B1 (VB-Audio Voicemeeter VAIO)"),
        ("b2", "Voicemeeter Out B2 (VB-Audio Voicemeeter VAIO)"),
        ("b3", "Voicemeeter Out B3 (VB-Audio Voicemeeter VAIO)"),
        ("cable", "CABLE Output (VB-Audio Virtual Cable)"),
    };

    private static List<string> Names(IEnumerable<(string Id, string Name)> c) => c.Select(x => x.Id).ToList();

    [Fact]
    public void Candidates_prefer_B3_then_A5_then_VB_Cable_and_never_a_microphone_or_a_relay_cable()
    {
        var c = SilentMic.Candidates(Pc, new HashSet<string>(), Array.Empty<string?>());
        Assert.Equal(new[] { "b3", "a5", "cable" }, Names(c));
    }

    [Fact]
    public void Candidates_skip_the_devices_the_relay_or_the_default_microphone_use()
    {
        var c = SilentMic.Candidates(Pc, new HashSet<string> { "b3" }, new string?[] { "CABLE Input (VB-Audio Virtual Cable)" });
        Assert.Equal(new[] { "a5" }, Names(c)); // B3 busy, CABLE Output is the other end of the relay's CABLE Input
    }

    [Fact]
    public void Candidates_keep_VB_Cable_B_when_the_relay_uses_cable_A()
    {
        var pc = Pc.Concat(new[] { ("ca", "CABLE-A Output (VB-Audio Cable A)"), ("cb", "CABLE-B Output (VB-Audio Cable B)") });
        var c = SilentMic.Candidates(pc, new HashSet<string>(), new string?[] { "CABLE-A Input (VB-Audio Cable A)" });
        Assert.DoesNotContain("ca", Names(c));
        Assert.Contains("cb", Names(c));
    }

    [Fact]
    public void Banana_has_no_spare_endpoint()
    {
        var banana = Pc.Where(d => d.Id is "mic" or "b1" or "b2" or "a1");
        Assert.Empty(SilentMic.Candidates(banana, new HashSet<string>(), Array.Empty<string?>()));
    }

    [Fact]
    public void Pick_takes_the_first_candidate_that_measures_silent()
    {
        var c = SilentMic.Candidates(Pc, new HashSet<string>(), Array.Empty<string?>());
        Assert.Equal("a5", SilentMic.Pick(c, id => id != "b3")!.Value.Id);
        Assert.Null(SilentMic.Pick(c, _ => false));
    }

    [Fact]
    public void Settings_sanitize_the_apps_and_the_shortcut()
    {
        var s = SettingsStore.Normalize(new AppSettings { AppMicMuteHotkey = "not a chord", AppMicMuteApps = new List<string> { " Discord.EXE ", "discord.exe", "" } });
        Assert.Null(s.AppMicMuteHotkey);
        Assert.Equal(new[] { "discord.exe" }, s.AppMicMuteApps);
        Assert.Equal("F8", SettingsStore.Normalize(new AppSettings { AppMicMuteHotkey = "f8" }).AppMicMuteHotkey);
    }

    [Fact]
    public void Validate_asks_for_an_app_only_when_the_feature_is_on()
    {
        Assert.DoesNotContain(new AppSettings().Validate(), e => e.Contains("per app"));
        Assert.Contains(new AppSettings { AppMicMuteEnabled = true }.Validate(), e => e.Contains("per app"));
        Assert.DoesNotContain(new AppSettings { AppMicMuteEnabled = true, AppMicMuteApps = { "discord.exe" } }.Validate(), e => e.Contains("per app"));
    }
}

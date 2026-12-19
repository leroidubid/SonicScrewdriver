using SonicScrewdriver.Audio;

namespace SonicScrewdriver.Tests.Audio;

public class VoicemeeterSetupTests
{
    private sealed class FakeRemote : IVoicemeeterRemote
    {
        public int LoginResult = 0;
        public int Type = 3;
        public int StartsAfterSleeps = 0; // type answers after this many sleeps when it was not running
        public bool Running = true;
        public int Sleeps, RunCalls, LogoutCalls;
        public int RunResult = 0;
        public bool RejectWrites;
        public readonly Dictionary<string, float> Values = new();
        public readonly List<string> Written = new();

        public int Login() => LoginResult;
        public int Logout() { LogoutCalls++; return 0; }
        public int RunVoicemeeter(int type) { RunCalls++; return RunResult; }
        public int GetVoicemeeterType(out int type) { type = Type; return Running ? 0 : -1; }
        public int IsParametersDirty() => 0;
        public int SetParameterFloat(string name, float value) { Written.Add(name); if (!RejectWrites) Values[name] = value; return 0; }
        public int GetParameterFloat(string name, out float value) { value = Values.TryGetValue(name, out var v) ? v : 0f; return 0; }
        public void Sleep(int ms) { Sleeps++; if (!Running && Sleeps >= StartsAfterSleeps) Running = true; }
    }

    [Theory]
    [InlineData(2, 1, 3)]
    [InlineData(2, 2, 4)]
    [InlineData(3, 1, 5)]
    [InlineData(3, 2, 6)]
    [InlineData(1, 1, -1)]
    public void Virtual_strips_follow_the_hardware_strips(int type, int cable, int strip) =>
        Assert.Equal(strip, VoicemeeterSetup.VirtualStrip(type, cable));

    [Fact]
    public void Cable_1_goes_to_B1_only_and_cable_2_to_B2_only_on_potato()
    {
        var plan = VoicemeeterSetup.FullPlan(VoicemeeterSetup.Potato).ToDictionary(p => p.Name, p => p.Value);
        Assert.Equal(1f, plan["Strip[5].B1"]);
        Assert.Equal(0f, plan["Strip[5].B2"]);
        Assert.Equal(0f, plan["Strip[5].B3"]);
        Assert.Equal(1f, plan["Strip[6].B2"]);
        Assert.Equal(0f, plan["Strip[6].B1"]);
        for (var a = 1; a <= 5; a++) { Assert.Equal(0f, plan[$"Strip[5].A{a}"]); Assert.Equal(0f, plan[$"Strip[6].A{a}"]); }
    }

    [Fact]
    public void The_plan_never_touches_another_strip_or_a_bus_and_banana_has_three_A_buses()
    {
        foreach (var type in new[] { 2, 3 })
            Assert.All(VoicemeeterSetup.FullPlan(type), p => Assert.Matches(type == 2
                ? @"^(Strip\[(3|4)\]\.(A[1-3]|B[1-2])|Strip\[[0-2]\]\.B[1-2])$"
                : @"^(Strip\[(5|6)\]\.(A[1-5]|B[1-3])|Strip\[[0-4]\]\.B[1-3])$", p.Name));
        Assert.Equal(16, VoicemeeterSetup.FullPlan(2).Count);
        Assert.All(VoicemeeterSetup.HardwarePlan(3), p => Assert.Equal(0f, p.Value));
        Assert.Empty(VoicemeeterSetup.FullPlan(1));
    }

    [Fact]
    public void Standard_has_no_cable_and_nothing_is_written()
    {
        var r = new FakeRemote { Type = 1 };
        var report = VoicemeeterSetup.Apply(r, 3, r.Sleep);
        Assert.Equal(SetupStatus.StandardOnly, report.Status);
        Assert.Empty(r.Written);
        Assert.Equal(1, r.LogoutCalls);
    }

    [Fact]
    public void A_running_voicemeeter_is_configured_and_read_back()
    {
        var r = new FakeRemote();
        r.Values["Strip[5].A1"] = 1;
        r.Values["Strip[6].B1"] = 1;
        var report = VoicemeeterSetup.Apply(r, 3, r.Sleep);
        Assert.Equal(SetupStatus.Ready, report.Status);
        Assert.Equal(0, r.RunCalls);
        Assert.Equal(new ParamChange("Strip[5].A1", 1, 0), report.Changes.Single(c => c.Name == "Strip[5].A1"));
        Assert.Equal(new ParamChange("Strip[6].B2", 0, 1), report.Changes.Single(c => c.Name == "Strip[6].B2"));
        Assert.DoesNotContain(r.Written, n => !n.StartsWith("Strip[5].") && !n.StartsWith("Strip[6].") && !System.Text.RegularExpressions.Regex.IsMatch(n, @"^Strip\[[0-4]\]\.B[1-3]$"));
    }

    [Fact]
    public void A_stopped_voicemeeter_is_started_and_awaited()
    {
        var r = new FakeRemote { LoginResult = 1, Running = false, StartsAfterSleeps = 3 };
        var report = VoicemeeterSetup.Apply(r, 3, r.Sleep);
        Assert.Equal(SetupStatus.Ready, report.Status);
        Assert.Equal(1, r.RunCalls);
    }

    [Fact]
    public void A_voicemeeter_that_never_starts_is_reported_after_the_timeout()
    {
        var r = new FakeRemote { LoginResult = 1, Running = false, StartsAfterSleeps = int.MaxValue };
        var report = VoicemeeterSetup.Apply(r, 3, r.Sleep, 1000);
        Assert.Equal(SetupStatus.CouldNotStart, report.Status);
        Assert.Empty(r.Written);
        Assert.Equal(1, r.LogoutCalls);
    }

    [Fact]
    public void A_failed_login_and_ignored_writes_are_reported()
    {
        Assert.Equal(SetupStatus.CouldNotStart, VoicemeeterSetup.Apply(new FakeRemote { LoginResult = -2 }, 3, _ => { }).Status);
        Assert.Equal(SetupStatus.Failed, VoicemeeterSetup.Apply(new FakeRemote { RejectWrites = true }, 3, _ => { }).Status);
    }

    private static readonly (string Id, string Name)[] Render =
    {
        ("a", "Haut-parleurs (2- USB Audio CODEC )"), ("b", "CABLE Input (VB-Audio Virtual Cable)"),
        ("c", "Voicemeeter Input (VB-Audio Voicemeeter VAIO)"), ("d", "Voicemeeter AUX Input (VB-Audio Voicemeeter VAIO)"),
        ("e", "Voicemeeter In 1 (VB-Audio Voicemeeter VAIO)"), ("f", "Voicemeeter VAIO3 Input (VB-Audio Voicemeeter VAIO)"),
        ("g", "Haut-parleurs (VB-Audio Voicemeeter VAIO)"),
    };
    private static readonly (string Id, string Name)[] Capture =
    {
        ("m", "Microphone (Razer BlackShark V2 HS 2.4)"), ("n", "CABLE Output (VB-Audio Virtual Cable)"),
        ("o", "Voicemeeter Out B1 (VB-Audio Voicemeeter VAIO)"), ("p", "Voicemeeter Out B2 (VB-Audio Voicemeeter VAIO)"),
        ("q", "Voicemeeter Out B3 (VB-Audio Voicemeeter VAIO)"), ("r", "Voicemeeter Out A1 (VB-Audio Voicemeeter VAIO)"),
    };

    [Fact]
    public void Relay_lists_keep_only_the_useful_voicemeeter_endpoints_with_friendly_labels()
    {
        var playback = RelayDevices.Filter(Render, false, n => $"Voicemeeter cable {n}");
        Assert.Equal(new[] { "Haut-parleurs (2- USB Audio CODEC )", "CABLE Input (VB-Audio Virtual Cable)", "Voicemeeter cable 1", "Voicemeeter cable 2" }, playback.Select(d => d.Name));
        var recording = RelayDevices.Filter(Capture, true, n => $"Voicemeeter cable {n}");
        Assert.Equal(new[] { "Microphone (Razer BlackShark V2 HS 2.4)", "CABLE Output (VB-Audio Virtual Cable)", "Voicemeeter cable 1", "Voicemeeter cable 2" }, recording.Select(d => d.Name));
    }

    [Fact]
    public void A_saved_hidden_device_stays_listed_under_its_own_name()
    {
        var kept = RelayDevices.Filter(Render, false, n => $"cable {n}", new HashSet<string> { "e" });
        Assert.Contains(kept, d => d.Id == "e" && d.Name.StartsWith("Voicemeeter In 1"));
    }

    [Fact]
    public void Cables_are_found_by_side_and_number()
    {
        Assert.Equal("c", RelayDevices.FindCable(Render, false, 1));
        Assert.Equal("d", RelayDevices.FindCable(Render, false, 2));
        Assert.Equal("o", RelayDevices.FindCable(Capture, true, 1));
        Assert.Equal("p", RelayDevices.FindCable(Capture, true, 2));
        Assert.Null(RelayDevices.FindCable(Render, true, 1));
    }

    [Fact]
    public void Banana_and_potato_count_as_two_cables_by_their_B1_and_B2_outputs()
    {
        var names = Capture.Select(c => (string?)c.Name).Append("Voicemeeter Out A2 (VB-Audio Voicemeeter VAIO)");
        Assert.Equal(3, VirtualCables.CountCableOutputs(names)); // CABLE Output + B1 + B2
        Assert.Equal(2, VirtualCables.CountCableOutputs(new[] { "Voicemeeter Out B1 (VB-Audio Voicemeeter VAIO)", "Voicemeeter Out B2 (VB-Audio Voicemeeter VAIO)", "Voicemeeter Out A1 (VB-Audio Voicemeeter VAIO)", "Razer" }));
        Assert.Equal(0, VirtualCables.CountCableOutputs(new[] { "Voicemeeter Out A1 (VB-Audio Voicemeeter VAIO)", "Voicemeeter Out A2 (VB-Audio Voicemeeter VAIO)" }));
    }

    [Fact]
    public void A_closed_voicemeeter_is_started_and_a_running_one_is_left_alone()
    {
        var closed = new FakeRemote { LoginResult = 1, Running = false };
        Assert.True(VoicemeeterSetup.StartIfNeeded(closed, 3, running: false));
        Assert.Equal(1, closed.RunCalls);
        Assert.Equal(1, closed.LogoutCalls);

        var running = new FakeRemote();
        Assert.False(VoicemeeterSetup.StartIfNeeded(running, 3, running: true));
        Assert.Equal(0, running.RunCalls);
        Assert.Empty(running.Written);

        var standard = new FakeRemote();
        Assert.False(VoicemeeterSetup.StartIfNeeded(standard, 1, running: false)); // Standard has no cables for the relay
        Assert.Equal(0, standard.RunCalls);
    }
}

using System.IO;
using NAudio.CoreAudioApi;
using SonicScrewdriver.Audio;
using SonicScrewdriver.Settings;

namespace SonicScrewdriver.Tests.Audio;

public class MicGateSettingsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory().FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    private static AppSettings Complete() => new()
    {
        MicRelayEnabled = true, MicGateHotkey = "Ctrl+Alt+G", MicGateSourceId = "real", MicGateDeviceId = "cable-in", MicGateTargetExe = "steam.exe",
    };

    [Fact]
    public void A_complete_setup_is_valid_and_defaults_to_hold()
    {
        Assert.Empty(new AppSettings().Validate());
        Assert.True(new AppSettings().MicGateHold);
        Assert.Empty(Complete().Validate());
    }

    [Theory]
    [InlineData("source")]
    [InlineData("cable")]
    [InlineData("app")]
    [InlineData("chord")]
    public void Each_missing_part_is_reported(string missing)
    {
        var s = Complete();
        if (missing == "source") s.MicGateSourceId = "";
        if (missing == "cable") s.MicGateDeviceId = "";
        if (missing == "app") s.MicGateTargetExe = "";
        if (missing == "chord") s.MicGateHotkey = "G";
        Assert.NotEmpty(s.Validate());
    }

    [Fact]
    public void A_disabled_relay_is_never_validated()
    {
        var s = Complete();
        s.MicRelayEnabled = false;
        s.MicGateSourceId = "";
        s.MicGateHotkey = "G";
        Assert.Empty(s.Validate());
    }

    [Fact]
    public void Swap_needs_a_second_cable_that_differs_from_the_first()
    {
        var s = Complete();
        s.MicGateSwap = true;
        Assert.NotEmpty(s.Validate());
        s.MicGateTargetCableId = "cable-in"; s.MicGateTargetMicId = "cable2-out";
        Assert.NotEmpty(s.Validate());
        s.MicGateTargetCableId = "cable2-in";
        Assert.Empty(s.Validate());
    }

    [Fact]
    public void The_shortcut_cannot_clash_with_another()
        => Assert.NotEmpty(new AppSettings { MicRelayEnabled = true, MicGateHotkey = "Ctrl+Alt+G", MicMuteHotkey = "ctrl+alt+g", MicGateSourceId = "r", MicGateDeviceId = "c", MicGateTargetExe = "a.exe" }.Validate());

    [Fact]
    public void Load_keeps_a_good_chord_and_trims_and_normalizes()
    {
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{ \"MicGateHotkey\": \"alt+ctrl+g\", \"MicGateDeviceId\": \" cable \", \"MicGateSourceId\": \" real \", \"MicGateTargetExe\": \" Steam \", \"MicGateDeviceName\": null }");
        var loaded = new SettingsStore(path).Load();
        Assert.Equal("Ctrl+Alt+G", loaded.MicGateHotkey);
        Assert.Equal("cable", loaded.MicGateDeviceId);
        Assert.Equal("real", loaded.MicGateSourceId);
        Assert.Equal("steam.exe", loaded.MicGateTargetExe);
        Assert.Equal("", loaded.MicGateDeviceName);
        Assert.True(loaded.MicGateHold);
        Assert.True(loaded.MicRelayEnabled); // an older file with a relay shortcut keeps it on
        File.WriteAllText(path, "{}");
        Assert.False(new SettingsStore(path).Load().MicRelayEnabled);
        File.WriteAllText(path, "{ \"MicGateHotkey\": \"alt+ctrl+g\", \"MicGateDeviceId\": \"cable\", \"MicGateSourceId\": \"real\", \"MicGateTargetExe\": \"steam\", \"MicRelayEnabled\": false }");
        Assert.False(new SettingsStore(path).Load().MicRelayEnabled);
        File.WriteAllText(path, "{ \"MicGateHotkey\": \"alt+ctrl+g\" }");

        File.WriteAllText(path, "{ \"MicMuteHotkey\": \"Ctrl+Alt+G\", \"MicGateHotkey\": \"alt+ctrl+g\" }");
        Assert.Null(new SettingsStore(path).Load().MicGateHotkey); // taken by the first one
    }
}

[Trait("Category", "Integration")]
public class MicGateIntegrationTests
{
    [Fact]
    public void Refuses_the_default_output_and_stays_off()
    {
        using var enumerator = new MMDeviceEnumerator();
        MMDevice? def;
        try { def = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Console); }
        catch (Exception) { return; } // no output device on this machine
        using var gate = new MicGate();
        Assert.False(gate.Start(def.ID, "", out var error));
        Assert.Contains("default output", error);
        Assert.False(gate.Active);
        gate.Stop(); // stopping an idle gate is harmless
    }

    [Fact]
    public void Unknown_device_fails_cleanly()
    {
        using var gate = new MicGate();
        Assert.False(gate.Start("{0.0.0.00000000}.{00000000-0000-0000-0000-000000000000}", "", out var error));
        Assert.NotEmpty(error);
        Assert.False(gate.Active);
    }
}

public class BareKeyShortcutTests
{
    [Theory]
    [InlineData(0x6D)] // numpad minus
    [InlineData(0x78)] // F9
    [InlineData(0x13)] // Pause
    public void A_key_that_does_not_type_can_be_a_shortcut_alone(int vk)
    {
        var name = SonicScrewdriver.Input.KeyNames.NameOf(vk)!;
        Assert.True(SonicScrewdriver.Input.Hotkey.TryParse(name, out var hotkey, allowBare: true));
        Assert.Equal(SonicScrewdriver.Input.Modifiers.None, hotkey.Modifiers);
        Assert.Equal(vk, hotkey.VirtualKey);
        Assert.Equal(name, hotkey.ToString()); // text round trip
        Assert.False(SonicScrewdriver.Input.Hotkey.TryParse(name, out _)); // not without the opt-in
    }

    [Fact]
    public void A_typing_key_alone_is_refused()
    {
        Assert.False(SonicScrewdriver.Input.Hotkey.TryParse("A", out _, allowBare: true));
        Assert.False(SonicScrewdriver.Input.Hotkey.TryParse("Space", out _, allowBare: true));
    }

    [Fact]
    public void Only_the_mute_and_microphone_shortcuts_take_a_bare_key()
    {
        var minus = SonicScrewdriver.Input.KeyNames.NameOf(0x6D)!;
        Assert.Empty(new AppSettings { MuteAllHotkey = minus, MicMuteHotkey = "F9", MicGateHotkey = "Pause", MicGateDeviceId = "x", MicGateSourceId = "r", MicGateTargetExe = "a.exe" }.Validate());
        Assert.NotEmpty(new AppSettings { MuteAllHotkey = "A" }.Validate());
        Assert.NotEmpty(new AppSettings { MuteAllHotkey = minus, MicMuteHotkey = minus }.Validate()); // twice
        Assert.NotEmpty(new AppSettings { CompetitiveHotkey = minus }.Validate()); // the mode shortcut stays a chord
    }
}

public class RelayWatchdogTests
{
    [Fact]
    public void Parse_accepts_only_the_watch_flag_with_a_pid()
    {
        Assert.True(RelayWatchdog.TryParse(new[] { "--watch", "123", "{0.0.1.00000000}.{abc}" }, out var pid, out var mic));
        Assert.Equal(123, pid);
        Assert.Equal("{0.0.1.00000000}.{abc}", mic);
        Assert.True(RelayWatchdog.TryParse(new[] { "--watch", "5" }, out pid, out mic));
        Assert.Equal("", mic);
        Assert.False(RelayWatchdog.TryParse(new[] { "--watch" }, out _, out _));
        Assert.False(RelayWatchdog.TryParse(new[] { "--watch", "x" }, out _, out _));
        Assert.False(RelayWatchdog.TryParse(new[] { "--watch", "0" }, out _, out _));
        Assert.False(RelayWatchdog.TryParse(new[] { "--mute", "1" }, out _, out _));
    }

    [Fact]
    public void A_crash_loop_stops_after_three_restarts_in_two_minutes()
    {
        var now = new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
        Assert.True(RelayWatchdog.AllowRestart(Array.Empty<DateTime>(), now));
        Assert.True(RelayWatchdog.AllowRestart(new[] { now.AddSeconds(-10), now.AddSeconds(-20) }, now));
        Assert.False(RelayWatchdog.AllowRestart(new[] { now.AddSeconds(-10), now.AddSeconds(-20), now.AddSeconds(-30) }, now));
        Assert.True(RelayWatchdog.AllowRestart(new[] { now.AddMinutes(-5), now.AddMinutes(-4), now.AddMinutes(-3) }, now));
    }
}

public class VirtualCablesTests
{
    [Theory]
    [InlineData("CABLE Output (VB-Audio Virtual Cable)", true)]
    [InlineData("Haut-parleurs (VB-Audio Virtual Cable)", true)]
    [InlineData("VoiceMeeter Input (VB-Audio VoiceMeeter VAIO)", true)]
    [InlineData("voicemeeter aux output", true)]
    [InlineData("Microphone (Razer BlackShark)", false)]
    [InlineData("Oculus Virtual Audio Device", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Names_of_virtual_cables_are_recognized(string? name, bool expected)
        => Assert.Equal(expected, VirtualCables.IsVirtualCableName(name));
}

public class SeveralCablesTests
{
    [Fact]
    public void Swap_needs_two_virtual_inputs()
    {
        Assert.Equal(1, VirtualCables.CountCableOutputs(new[] { "Microphone (Razer)", "CABLE Output (VB-Audio Virtual Cable)" }));
        Assert.Equal(2, VirtualCables.CountCableOutputs(new[] { "CABLE-A Output (VB-Audio Cable A)", "CABLE-B Output (VB-Audio Cable B)" }));
        Assert.Equal(2, VirtualCables.CountCableOutputs(new[] { "VoiceMeeter Output (VB-Audio VoiceMeeter VAIO)", "VoiceMeeter Aux Output (VB-Audio VoiceMeeter AUX VAIO)", "Razer" }));
    }
}

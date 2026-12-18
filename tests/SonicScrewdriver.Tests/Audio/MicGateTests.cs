using System.IO;
using NAudio.CoreAudioApi;
using SonicScrewdriver.Audio;
using SonicScrewdriver.Settings;

namespace SonicScrewdriver.Tests.Audio;

public class MicGateSettingsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory().FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void Shortcut_needs_an_output_device_and_a_valid_chord()
    {
        Assert.Empty(new AppSettings().Validate());
        Assert.Empty(new AppSettings { MicGateHotkey = "Ctrl+Alt+G", MicGateDeviceId = "cable" }.Validate());
        Assert.NotEmpty(new AppSettings { MicGateHotkey = "Ctrl+Alt+G" }.Validate());
        Assert.NotEmpty(new AppSettings { MicGateHotkey = "G", MicGateDeviceId = "cable" }.Validate());
        Assert.NotEmpty(new AppSettings { MicGateHotkey = "Ctrl+Alt+G", MicGateDeviceId = "cable", MicMuteHotkey = "ctrl+alt+g" }.Validate());
    }

    [Fact]
    public void Load_keeps_a_good_chord_and_drops_a_taken_or_invalid_one()
    {
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{ \"MicGateHotkey\": \"alt+ctrl+g\", \"MicGateDeviceId\": \" cable \", \"MicGateDeviceName\": null }");
        var loaded = new SettingsStore(path).Load();
        Assert.Equal("Ctrl+Alt+G", loaded.MicGateHotkey);
        Assert.Equal("cable", loaded.MicGateDeviceId);
        Assert.Equal("", loaded.MicGateDeviceName);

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
        Assert.False(gate.Start(def.ID, out var error));
        Assert.Contains("default output", error);
        Assert.False(gate.Active);
        gate.Stop(); // stopping an idle gate is harmless
    }

    [Fact]
    public void Unknown_device_fails_cleanly()
    {
        using var gate = new MicGate();
        Assert.False(gate.Start("{0.0.0.00000000}.{00000000-0000-0000-0000-000000000000}", out var error));
        Assert.NotEmpty(error);
        Assert.False(gate.Active);
    }
}

using System.Diagnostics;
using SonicScrewdriver.Audio;

namespace SonicScrewdriver.Tests.Audio;

public class AudioPolicyIdTests
{
    private const string Id = "{0.0.0.00000000}.{6b3c0b4e-7b1f-4a3a-9a3c-1234567890ab}";

    [Fact]
    public void Persisted_id_roundtrips()
        => Assert.Equal(Id, AudioPolicy.MmDeviceIdFromPersisted(AudioPolicy.PersistedId(Id)));

    [Fact]
    public void Capture_ids_use_the_capture_interface_and_roundtrip()
    {
        var capture = AudioPolicy.PersistedId(Id, AudioFlow.Capture);
        Assert.NotEqual(AudioPolicy.PersistedId(Id), capture);
        Assert.EndsWith("#{2eef81be-33fa-4800-9670-1cd474972c3f}", capture);
        Assert.Equal(Id, AudioPolicy.MmDeviceIdFromPersisted(capture));
    }

    [Fact]
    public void Foreign_strings_are_rejected()
        => Assert.Null(AudioPolicy.MmDeviceIdFromPersisted("something else"));
}

[Trait("Category", "Integration")]
public class AudioPolicyIntegrationTests
{
    [Fact]
    public void Per_app_device_set_get_and_reset_on_this_process()
    {
        using var svc = new AudioSessionService();
        var device = svc.GetDevices().FirstOrDefault();
        if (device is null) return; // no output device on this machine
        var pid = Environment.ProcessId;
        try
        {
            Assert.True(AudioPolicy.SetAppDevice(pid, device.Id));
            Assert.Equal(device.Id, AudioPolicy.GetAppDevice(pid));
        }
        finally
        {
            Assert.True(AudioPolicy.SetAppDevice(pid, null));
        }
        Assert.Null(AudioPolicy.GetAppDevice(pid));
    }

    [Fact]
    public void Per_app_microphone_set_get_and_reset_on_this_process()
    {
        var mic = CaptureDevices.List().FirstOrDefault();
        if (mic is null) return; // no microphone on this machine
        var pid = Environment.ProcessId;
        try
        {
            Assert.True(AudioPolicy.SetAppDevice(pid, mic.Id, AudioFlow.Capture));
            Assert.Equal(mic.Id, AudioPolicy.GetAppDevice(pid, AudioFlow.Capture));
            Assert.Null(AudioPolicy.GetAppDevice(pid)); // the output side is untouched
        }
        finally
        {
            Assert.True(AudioPolicy.SetAppDevice(pid, null, AudioFlow.Capture));
        }
        Assert.Null(AudioPolicy.GetAppDevice(pid, AudioFlow.Capture));
    }

    [Fact]
    public void Lists_devices_with_default_first()
    {
        using var svc = new AudioSessionService();
        var devices = svc.GetDevices();
        if (devices.Count == 0) return;
        Assert.True(devices[0].IsDefault);
        Assert.All(devices, d => Assert.InRange(d.Volume, 0f, 1f));
    }
}

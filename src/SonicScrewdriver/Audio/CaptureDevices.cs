using NAudio.CoreAudioApi;

namespace SonicScrewdriver.Audio;

public sealed record CaptureDevice(string Id, string Name);

/// <summary>The microphones (input devices) that are plugged in and enabled.</summary>
public static class CaptureDevices
{
    public static IReadOnlyList<CaptureDevice> List()
    {
        var result = new List<CaptureDevice>();
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
            {
                using (device) result.Add(new CaptureDevice(device.ID, device.FriendlyName));
            }
        }
        catch (Exception) { /* no audio service: no microphone to offer */ }
        return result;
    }

    /// <summary>The Windows default microphone, unless it is a virtual cable (then null: the real one is not known).</summary>
    public static CaptureDevice? DefaultReal()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console);
            return VirtualCables.IsVirtualCableName(device.FriendlyName) ? null : new CaptureDevice(device.ID, device.FriendlyName);
        }
        catch (Exception) { return null; }
    }
}

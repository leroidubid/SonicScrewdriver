using NAudio.CoreAudioApi;

namespace SonicScrewdriver.Audio;

/// <summary>Finds out whether a virtual audio cable (VB-Cable, Voicemeeter...) is installed, from the names of the audio devices.</summary>
public static class VirtualCables
{
    private static readonly string[] Markers = { "CABLE Input", "CABLE Output", "VB-Audio", "VoiceMeeter" };

    /// <summary>Pure: true for the name of a device that belongs to VB-Cable or Voicemeeter.</summary>
    public static bool IsVirtualCableName(string? name) =>
        !string.IsNullOrEmpty(name) && Markers.Any(m => name.Contains(m, StringComparison.OrdinalIgnoreCase));

    /// <summary>Pure: how many of these input devices are virtual cable outputs. Two or more allow the swap mode.</summary>
    public static int CountCableOutputs(IEnumerable<string?> captureNames) =>
        captureNames.Count(n => IsVirtualCableName(n) && IsCableOutput(n));

    /// <summary>
    /// Voicemeeter Banana and Potato list a dozen recording devices ("Voicemeeter Out A1..A5, B1..B3"), but only B1 and B2 can be a
    /// cable of their own (see <see cref="VoicemeeterSetup"/>): the others do not count. The older single outputs and VB-Cable count as before.
    /// </summary>
    private static bool IsCableOutput(string? name) =>
        name is null || !name.StartsWith("Voicemeeter Out ", StringComparison.OrdinalIgnoreCase)
        || RelayDevices.Classify(name, capture: true).Kind == RelayDevices.Kind.Cable;

    /// <summary>True when at least two virtual cables are installed (Voicemeeter, or VB-Cable A+B): the swap mode needs two.</summary>
    public static bool HasSeveralCables() => CountCableOutputs(CaptureDevices.List().Select(d => d.Name)) >= 2;

    /// <summary>True when an enabled input or output device is a virtual cable.</summary>
    public static bool IsInstalled()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            foreach (var flow in new[] { DataFlow.Render, DataFlow.Capture })
                foreach (var device in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
                    using (device)
                        if (IsVirtualCableName(device.FriendlyName)) return true;
        }
        catch (Exception) { /* no audio service: nothing to offer */ }
        return false;
    }
}

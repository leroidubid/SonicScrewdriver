using NAudio.CoreAudioApi;
using SonicScrewdriver.Settings;

namespace SonicScrewdriver.Audio;

/// <summary>Finds the silent recording endpoint of this PC (the part of "Microphone per app" that touches the audio devices).</summary>
public static class AppMicEndpoint
{
    /// <summary>The candidates now: silent-looking virtual outputs that neither the relay nor the default microphone use.</summary>
    public static List<(string Id, string Name)> Candidates(AppSettings s)
    {
        var inUse = new HashSet<string>(StringComparer.Ordinal);
        var renderNames = new List<string?>();
        if (s.MicRelayEnabled == true)
        {
            foreach (var id in new[] { s.MicGateSourceId, s.MicGateCableOutId, s.MicGateTargetMicId }) if (id.Length > 0) inUse.Add(id);
            renderNames.Add(s.MicGateDeviceName);
            renderNames.Add(s.MicGateTargetCableName);
        }
        if (DefaultCaptureId() is { } def) inUse.Add(def);
        return SilentMic.Candidates(CaptureDevices.List().Select(d => (d.Id, d.Name)), inUse, renderNames);
    }

    /// <summary>The first candidate that really records silence for a moment (nothing is routed to it), or null. Blocks about 0.3 s per candidate tried.</summary>
    public static (string Id, string Name)? Find(AppSettings s) => SilentMic.Pick(Candidates(s), IsSilent);

    private static string? DefaultCaptureId()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console);
            return device.ID;
        }
        catch (Exception) { return null; }
    }

    /// <summary>Records 300 ms from the endpoint: silent when every sample is zero. An endpoint that cannot be opened is not silent.</summary>
    private static bool IsSilent(string deviceId)
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDevice(deviceId);
            using var capture = new NAudio.CoreAudioApi.WasapiCapture(device);
            var loud = false;
            capture.DataAvailable += (_, e) =>
            {
                for (var i = 0; i + 3 < e.BytesRecorded && !loud; i += 4)
                    if (BitConverter.ToSingle(e.Buffer, i) != 0f) loud = true;
            };
            capture.StartRecording();
            Thread.Sleep(300);
            capture.StopRecording();
            return !loud;
        }
        catch (Exception) { return false; }
    }
}

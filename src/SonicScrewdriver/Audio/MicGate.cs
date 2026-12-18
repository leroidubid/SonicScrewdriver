using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace SonicScrewdriver.Audio;

/// <summary>
/// Sends the default microphone to one output device, normally the input of a virtual audio cable, while it is on.
/// An app that records from that cable's output hears the microphone only during that time; apps set to another
/// microphone never hear it. Nothing runs while it is off (no stream is open).
/// </summary>
public sealed class MicGate : IDisposable
{
    private WasapiCapture? _capture;
    private WasapiOut? _out;

    public bool Active => _capture is not null;

    /// <summary>
    /// Starts the relay to the output device <paramref name="outputDeviceId"/>. Refused (with the reason in <paramref name="error"/>)
    /// when that device is one of the default outputs: the microphone would then play in the user's own headphones or speakers.
    /// </summary>
    public bool Start(string outputDeviceId, out string error)
    {
        Stop();
        error = "";
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            if (IsDefaultOutput(enumerator, outputDeviceId))
            {
                error = "That is your default output: choose the virtual cable instead.";
                return false;
            }
            using var target = enumerator.GetDevice(outputDeviceId);
            using var mic = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console);
            var capture = new WasapiCapture(mic);
            var buffer = new BufferedWaveProvider(capture.WaveFormat)
            {
                DiscardOnBufferOverflow = true,
                ReadFully = true, // silence, not a stall, when the microphone has nothing yet
            };
            var output = new WasapiOut(target, AudioClientShareMode.Shared, true, 40);
            capture.DataAvailable += (_, e) => buffer.AddSamples(e.Buffer, 0, e.BytesRecorded);
            output.Init(buffer);
            _capture = capture;
            _out = output;
            output.Play();
            capture.StartRecording();
            return true;
        }
        catch (Exception ex)
        {
            Stop();
            error = ex is System.Runtime.InteropServices.COMException ? "That output or microphone is not available." : ex.Message;
            return false;
        }
    }

    public void Stop()
    {
        var capture = _capture;
        var output = _out;
        _capture = null;
        _out = null;
        try { capture?.StopRecording(); } catch (Exception) { }
        try { output?.Stop(); } catch (Exception) { }
        capture?.Dispose();
        output?.Dispose();
    }

    public void Dispose() => Stop();

    private static bool IsDefaultOutput(MMDeviceEnumerator enumerator, string id)
    {
        foreach (var role in new[] { Role.Console, Role.Multimedia, Role.Communications })
        {
            try
            {
                using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, role);
                if (string.Equals(device.ID, id, StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch (Exception) { /* no default output for this role */ }
        }
        return false;
    }
}

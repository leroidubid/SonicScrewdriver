using NAudio.CoreAudioApi;
using NAudio.Wave;
using SonicScrewdriver.Localization;

namespace SonicScrewdriver.Audio;

/// <summary>
/// Relays a microphone to one output device, the input of a virtual audio cable. Apps that record from the cable's output hear
/// the microphone through it; while <see cref="Paused"/> they hear silence (an app that records from the real microphone
/// directly is not affected). Nothing is open while it is stopped.
/// </summary>
public sealed class MicGate : IDisposable
{
    private WasapiCapture? _capture;
    private WasapiOut? _out;

    private volatile bool _paused;

    public bool Active => _capture is not null;

    /// <summary>True: the cable gets silence (the microphone is still read, so resuming is instant).</summary>
    public bool Paused { get => _paused; set => _paused = value; }

    /// <summary>
    /// Starts the relay of the microphone <paramref name="sourceDeviceId"/> (empty: the default one) to the output device <paramref name="outputDeviceId"/>. It starts with sound on (not paused). Refused (with the reason in <paramref name="error"/>)
    /// when that device is one of the default outputs: the microphone would then play in the user's own headphones or speakers.
    /// </summary>
    public bool Start(string outputDeviceId, string sourceDeviceId, out string error)
    {
        Stop();
        error = "";
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            if (IsDefaultOutput(enumerator, outputDeviceId))
            {
                error = Loc.T("That is your default output: choose the virtual cable instead.");
                return false;
            }
            using var target = enumerator.GetDevice(outputDeviceId);
            using var mic = string.IsNullOrWhiteSpace(sourceDeviceId)
                ? enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console)
                : enumerator.GetDevice(sourceDeviceId);
            if (mic.FriendlyName.Contains("cable output", StringComparison.OrdinalIgnoreCase))
            {
                error = Loc.T("That is the cable's output: choose your real microphone.");
                return false;
            }
            var capture = new WasapiCapture(mic, true, 10); // event driven, 10 ms chunks: the polling default would hold the voice back for ~50 ms
            var buffer = new BufferedWaveProvider(capture.WaveFormat)
            {
                DiscardOnBufferOverflow = true,
                ReadFully = true, // silence, not a stall, when the microphone has nothing yet
            };
            var output = new WasapiOut(target, AudioClientShareMode.Shared, true, 10); // the 10 ms period of Windows itself: measured about 18 ms less than 20 (and 35 ms less than 40) from the click to the cable's output
            // Two devices never run on exactly the same clock: a backlog beyond 40 ms is dropped instead of growing into a delay.
            capture.DataAvailable += (_, e) => { if (!_paused && buffer.BufferedDuration.TotalMilliseconds < 40) buffer.AddSamples(e.Buffer, 0, e.BytesRecorded); };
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
            error = ex is System.Runtime.InteropServices.COMException ? Loc.T("That output or microphone is not available.") : ex.Message;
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

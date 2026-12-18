using NAudio.CoreAudioApi;

namespace SonicScrewdriver.UI;

/// <summary>An active microphone that is not the default one, as listed in the mixer.</summary>
public sealed record MicChoice(string Id, string Name)
{
    /// <summary>The active capture endpoints except the default (console) one. Empty on any failure.</summary>
    public static List<MicChoice> Others()
    {
        var list = new List<MicChoice>();
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            string? defaultId = null;
            try { using var d = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console); defaultId = d.ID; } catch (Exception) { }
            foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
            {
                using (device)
                    if (device.ID != defaultId) list.Add(new MicChoice(device.ID, device.FriendlyName));
            }
        }
        catch (Exception) { list.Clear(); }
        return list;
    }
}

using Microsoft.Win32;

namespace SonicScrewdriver.Audio;

/// <summary>
/// State of the Windows night light. There is no public API: the state lives in a binary value of the current user's
/// registry (CloudStore). Format observed on Windows 10/11, not documented by Microsoft: the blob starts with 43 42 01 00,
/// and byte 18 is 0x15 when the light is on, 0x13 when it is off. Anything else is "unknown" (null).
/// </summary>
public static class NightLight
{
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current\default$windows.data.bluelightreduction.bluelightreductionstate\windows.data.bluelightreduction.bluelightreductionstate";

    /// <summary>True on, false off, null when the blob is missing or not in the known format.</summary>
    public static bool? Parse(byte[]? data)
    {
        if (data is null || data.Length < 19 || data[0] != 0x43 || data[1] != 0x42 || data[2] != 0x01 || data[3] != 0x00) return null;
        return data[18] switch { 0x15 => true, 0x13 => false, _ => null };
    }

    /// <summary>The current state, or null when it cannot be read (never throws).</summary>
    public static bool? IsOn()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
            return Parse(key?.GetValue("Data") as byte[]);
        }
        catch (Exception) { return null; }
    }
}

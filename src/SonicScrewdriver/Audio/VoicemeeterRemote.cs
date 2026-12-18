using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace SonicScrewdriver.Audio;

/// <summary>
/// The few calls of the official Voicemeeter Remote API that the relay setup needs. Every method returns the raw API result
/// (0 = OK) so a fake can stand in for the real DLL in tests. All calls of one setup must come from the same thread, between
/// <see cref="Login"/> and <see cref="Logout"/>.
/// </summary>
public interface IVoicemeeterRemote
{
    /// <summary>VBVMR_Login: 0 = connected, 1 = OK but Voicemeeter is not running (call <see cref="RunVoicemeeter"/>), negative = failure.</summary>
    int Login();
    /// <summary>VBVMR_Logout.</summary>
    int Logout();
    /// <summary>VBVMR_RunVoicemeeter(type): 1 Standard, 2 Banana, 3 Potato. Starts it; it needs a moment before it answers.</summary>
    int RunVoicemeeter(int type);
    /// <summary>VBVMR_GetVoicemeeterType: 0 = OK and <paramref name="type"/> is 1 Standard, 2 Banana, 3 Potato; negative when no Voicemeeter answers.</summary>
    int GetVoicemeeterType(out int type);
    /// <summary>VBVMR_IsParametersDirty: 1 when a parameter changed since the last call (the values must be re-read), 0 otherwise.</summary>
    int IsParametersDirty();
    /// <summary>VBVMR_SetParameterFloat("Strip[5].B1", 1).</summary>
    int SetParameterFloat(string name, float value);
    /// <summary>VBVMR_GetParameterFloat("Strip[5].B1", &amp;value).</summary>
    int GetParameterFloat(string name, out float value);
}

/// <summary>The real Remote API, loaded from the Voicemeeter install folder (VoicemeeterRemote64.dll in a 64-bit process). No NuGet package, no copy of the DLL.</summary>
public sealed class VoicemeeterRemote : IVoicemeeterRemote, IDisposable
{
    private const string UninstallKey = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\VB:Voicemeeter {17359A74-1236-5467}";
    private const string DefaultFolder = @"C:\Program Files (x86)\VB\Voicemeeter";

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int NoArg();
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int OneInt(int a);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetInt(out int a);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetFloat([MarshalAs(UnmanagedType.LPStr)] string name, float value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetFloat([MarshalAs(UnmanagedType.LPStr)] string name, out float value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetString([MarshalAs(UnmanagedType.LPStr)] string name, byte[] buffer);

    private readonly IntPtr _lib;
    private readonly NoArg _login, _logout, _dirty;
    private readonly OneInt _run;
    private readonly GetInt _type;
    private readonly SetFloat _set;
    private readonly GetFloat _get;
    private readonly GetString _getString;

    private VoicemeeterRemote(IntPtr lib)
    {
        _lib = lib;
        _login = Export<NoArg>("VBVMR_Login");
        _logout = Export<NoArg>("VBVMR_Logout");
        _run = Export<OneInt>("VBVMR_RunVoicemeeter");
        _type = Export<GetInt>("VBVMR_GetVoicemeeterType");
        _dirty = Export<NoArg>("VBVMR_IsParametersDirty");
        _set = Export<SetFloat>("VBVMR_SetParameterFloat");
        _get = Export<GetFloat>("VBVMR_GetParameterFloat");
        _getString = Export<GetString>("VBVMR_GetParameterStringA"); // char* out, 512 bytes
    }

    private T Export<T>(string name) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(_lib, name));

    /// <summary>The Voicemeeter folder: the one of the installer's uninstall entry, else the default one. Null when there is no Remote DLL in it.</summary>
    public static string? FindFolder()
    {
        var dll = Environment.Is64BitProcess ? "VoicemeeterRemote64.dll" : "VoicemeeterRemote.dll";
        var candidates = new List<string>();
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(UninstallKey);
            if (key?.GetValue("UninstallString") is string uninstall)
            {
                var path = uninstall.Trim().Trim('"');
                var exe = path.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                if (exe > 0) path = path[..(exe + 4)];
                var dir = System.IO.Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) candidates.Add(dir);
            }
        }
        catch (Exception) { /* unreadable registry: the default folder below */ }
        candidates.Add(DefaultFolder);
        return candidates.FirstOrDefault(d => System.IO.File.Exists(System.IO.Path.Combine(d, dll)));
    }

    /// <summary>True when the Remote DLL is on this machine (Voicemeeter is installed).</summary>
    public static bool IsInstalled() => FindFolder() is not null;

    /// <summary>Loads the DLL, or null when Voicemeeter is not installed or the DLL cannot load.</summary>
    public static VoicemeeterRemote? TryLoad()
    {
        var folder = FindFolder();
        if (folder is null) return null;
        try
        {
            var lib = NativeLibrary.Load(System.IO.Path.Combine(folder, Environment.Is64BitProcess ? "VoicemeeterRemote64.dll" : "VoicemeeterRemote.dll"));
            try { return new VoicemeeterRemote(lib); }
            catch (Exception) { NativeLibrary.Free(lib); throw; }
        }
        catch (Exception) { return null; }
    }

    public int Login() => _login();
    public int Logout() => _logout();
    public int RunVoicemeeter(int type) => _run(type);
    public int GetVoicemeeterType(out int type) => _type(out type);
    public int IsParametersDirty() => _dirty();
    public int SetParameterFloat(string name, float value) => _set(name, value);
    public int GetParameterFloat(string name, out float value) => _get(name, out value);

    /// <summary>VBVMR_GetParameterStringA, for a text parameter such as "Strip[5].Label". Null when it fails.</summary>
    public string? GetParameterString(string name)
    {
        var buffer = new byte[512];
        if (_getString(name, buffer) != 0) return null;
        var end = Array.IndexOf(buffer, (byte)0);
        return Encoding.Default.GetString(buffer, 0, end < 0 ? buffer.Length : end);
    }

    public void Dispose() => NativeLibrary.Free(_lib);
}

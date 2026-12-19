using System.Runtime.InteropServices;

namespace SonicScrewdriver.Automation;

/// <summary>
/// Names of the running executables, from a toolhelp snapshot of the process list: no process is ever opened, so
/// there is no handle on any game and no access right to be logged by an anti-cheat.
/// </summary>
public static class ProcessNames
{
    private const uint TH32CS_SNAPPROCESS = 0x2;
    private static readonly IntPtr InvalidHandle = new(-1);

    /// <summary>The Microsoft Edge WebView2 helper process: games and apps that embed a web view play their sound from it.</summary>
    public const string WebView2 = "msedgewebview2.exe";

    /// <summary>
    /// The first ancestor of <paramref name="pid"/> whose exe is not <paramref name="helperExe"/> (its own exe name, lower
    /// case), from the process list: no process is opened. Null when the chain is broken (parent gone) or loops.
    /// </summary>
    public static (int Pid, string Exe)? OwnerOf(int pid, string helperExe) => Owner(Snapshot(), pid, helperExe);

    /// <summary>Pure part of <see cref="OwnerOf"/>: walks the parent links of <paramref name="processes"/> (pid to parent and exe).</summary>
    public static (int Pid, string Exe)? Owner(IReadOnlyDictionary<int, (int Parent, string Exe)> processes, int pid, string helperExe)
    {
        var seen = new HashSet<int>();
        var current = pid;
        while (seen.Add(current) && processes.TryGetValue(current, out var p))
        {
            if (!string.Equals(p.Exe, helperExe, StringComparison.OrdinalIgnoreCase)) return (current, p.Exe);
            current = p.Parent;
        }
        return null;
    }

    private static Dictionary<int, (int Parent, string Exe)> Snapshot()
    {
        var map = new Dictionary<int, (int Parent, string Exe)>();
        var snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snapshot == InvalidHandle) return map;
        try
        {
            var entry = new PROCESSENTRY32 { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32>() };
            for (var ok = Process32First(snapshot, ref entry); ok; ok = Process32Next(snapshot, ref entry))
                map[(int)entry.th32ProcessID] = ((int)entry.th32ParentProcessID, entry.szExeFile);
        }
        finally { CloseHandle(snapshot); }
        return map;
    }

    /// <summary>The ids of the running processes of <paramref name="exe"/> (e.g. "discord.exe"), from the process list.</summary>
    public static IReadOnlyList<int> PidsOf(string exe)
        => Snapshot().Where(p => string.Equals(p.Value.Exe, exe, StringComparison.OrdinalIgnoreCase)).Select(p => p.Key).ToList();

    /// <summary>Lower-case exe names ("valorant.exe"); empty if the snapshot cannot be taken.</summary>
    public static HashSet<string> Running()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snapshot == InvalidHandle) return names;
        try
        {
            var entry = new PROCESSENTRY32 { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32>() };
            for (var ok = Process32First(snapshot, ref entry); ok; ok = Process32Next(snapshot, ref entry))
                names.Add(entry.szExeFile.ToLowerInvariant());
        }
        finally { CloseHandle(snapshot); }
        return names;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PROCESSENTRY32
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public UIntPtr th32DefaultHeapID;
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32First(IntPtr snapshot, ref PROCESSENTRY32 entry);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32Next(IntPtr snapshot, ref PROCESSENTRY32 entry);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}

using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace SonicScrewdriver.Audio;

/// <summary>
/// A tiny second process (the same exe, <c>--watch &lt;pid&gt; &lt;microphone id&gt;</c>) that runs while the microphone relay does.
/// When the app ends without saying it was a normal exit, it puts the real microphone back as the Windows default and starts
/// the app again, so a crash does not leave every other app listening to a silent cable.
/// </summary>
public static class RelayWatchdog
{
    private const string Flag = "--watch";
    private const int MaxRestarts = 3;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(2);

    private static string EventName(int pid) => $"Local\\SonicScrewdriverClean{pid.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>True for <c>--watch &lt;pid&gt; [microphone id]</c>.</summary>
    public static bool TryParse(IReadOnlyList<string> args, out int pid, out string micId)
    {
        pid = 0;
        micId = "";
        if (args.Count < 2 || args.Count > 3 || args[0] != Flag) return false;
        if (!int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out pid) || pid <= 0) return false;
        if (args.Count == 3) micId = args[2];
        return true;
    }

    /// <summary>Starts the watcher for this process; null when it cannot be started.</summary>
    public static Process? Spawn(int pid, string micId)
    {
        try
        {
            if (Environment.ProcessPath is not { } exe) return null;
            var info = new ProcessStartInfo(NamedCopy(exe)) { UseShellExecute = false, CreateNoWindow = true };
            info.ArgumentList.Add(Flag);
            info.ArgumentList.Add(pid.ToString(CultureInfo.InvariantCulture));
            if (micId.Length > 0) info.ArgumentList.Add(micId);
            return Process.Start(info);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { return null; }
    }

    /// <summary>
    /// A copy of the exe named "... (watchdog).exe" next to it, so the watcher has its own name in the task manager (the apphost finds its
    /// program by a stored relative path, so a copy in the same folder runs the same app). Falls back to the exe itself when the folder is read-only.
    /// </summary>
    private static string NamedCopy(string exe)
    {
        try
        {
            var copy = Path.Combine(Path.GetDirectoryName(exe)!, Path.GetFileNameWithoutExtension(exe) + " (watchdog).exe");
            var source = new FileInfo(exe);
            if (!File.Exists(copy) || new FileInfo(copy).Length != source.Length || new FileInfo(copy).LastWriteTimeUtc != source.LastWriteTimeUtc)
            {
                try { File.Copy(exe, copy, overwrite: true); File.SetLastWriteTimeUtc(copy, source.LastWriteTimeUtc); }
                catch (IOException) when (File.Exists(copy)) { /* in use by a running watcher: keep it */ }
            }
            return copy;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return exe; }
    }

    /// <summary>Tells the watcher (if any) that this process is ending on purpose.</summary>
    public static void SignalCleanExit()
    {
        try
        {
            using var clean = new EventWaitHandle(false, EventResetMode.ManualReset, EventName(Environment.ProcessId));
            clean.Set();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or WaitHandleCannotBeOpenedException) { }
    }

    /// <summary>Pure: another restart is allowed when fewer than <see cref="MaxRestarts"/> happened in the last two minutes.</summary>
    public static bool AllowRestart(IEnumerable<DateTime> previous, DateTime now) =>
        previous.Count(t => now - t < Window && t <= now) < MaxRestarts;

    /// <summary>Waits for <paramref name="pid"/> to end; after anything but a normal exit, restores the microphone and restarts the app.</summary>
    public static void Run(int pid, string micId)
    {
        using var clean = new EventWaitHandle(false, EventResetMode.ManualReset, EventName(pid));
        try
        {
            using var parent = Process.GetProcessById(pid);
            parent.WaitForExit();
        }
        catch (ArgumentException) { /* already gone */ }
        if (clean.WaitOne(0)) return;

        if (micId.Length > 0) AudioPolicy.SetDefaultDevice(micId);
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SonicScrewdriver", "relay-restarts.txt");
        var now = DateTime.UtcNow;
        var previous = new List<DateTime>();
        try
        {
            if (File.Exists(path))
                foreach (var line in File.ReadAllLines(path))
                    if (long.TryParse(line, NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)) previous.Add(new DateTime(ticks, DateTimeKind.Utc));
        }
        catch (IOException) { }
        if (!AllowRestart(previous, now)) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllLines(path, previous.Where(t => now - t < Window).Append(now).Select(t => t.Ticks.ToString(CultureInfo.InvariantCulture)));
        }
        catch (IOException) { }
        try { if (Environment.ProcessPath is { } exe) Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false }); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }
}

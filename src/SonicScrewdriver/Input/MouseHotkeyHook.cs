using System.ComponentModel;
using SonicScrewdriver.Settings;
using System.Runtime.InteropServices;
using static SonicScrewdriver.Interop.NativeMethods;

namespace SonicScrewdriver.Input;

/// <summary>
/// Low-level mouse hook for the shortcuts that use the middle button or the two side buttons (RegisterHotKey cannot see the
/// mouse). Runs on its own thread so a busy UI thread never makes Windows drop it. A press that matches a chord exactly (same
/// modifiers) is swallowed, with its release, so the click does not also act in the program under the cursor; any other click
/// passes untouched. <c>onPressed</c> runs on the hook thread and must post its work elsewhere.
/// </summary>
public sealed class MouseHotkeyHook : IDisposable
{
    public const int VkMiddle = 0x04, VkX1 = 0x05, VkX2 = 0x06;
    private const int WH_MOUSE_LL = 14, WM_MBUTTONDOWN = 0x207, WM_MBUTTONUP = 0x208, WM_XBUTTONDOWN = 0x20B, WM_XBUTTONUP = 0x20C;

    [StructLayout(LayoutKind.Sequential)]
    private struct MSLLHOOKSTRUCT { public int x, y; public uint mouseData, flags, time; public UIntPtr dwExtraInfo; }

    private readonly Action<string> _onPressed;
    private readonly LowLevelKeyboardProc _proc;
    private volatile IReadOnlyDictionary<Hotkey, string> _chords = new Dictionary<Hotkey, string>();
    private readonly HashSet<int> _swallowed = new(); // buttons whose press was taken: touched only on the hook thread
    private Thread? _thread;
    private uint _threadId;
    private IntPtr _hook;

    public MouseHotkeyHook(Action<string> onPressed)
    {
        _onPressed = onPressed;
        _proc = HookProc;
    }

    /// <summary>True for the virtual keys that stand for a mouse button.</summary>
    public static bool IsMouseButton(int vk) => vk is VkMiddle or VkX1 or VkX2;

    /// <summary>The chords to watch (each on a mouse button) and the id raised for each. Installs or removes the hook as needed.</summary>
    public void Set(IReadOnlyDictionary<Hotkey, string> chords)
    {
        _chords = chords;
        if (chords.Count == 0) Stop(); else Start();
    }

    private void Start()
    {
        if (_thread is not null) return;
        using var ready = new ManualResetEventSlim();
        Exception? error = null;
        _thread = new Thread(() =>
        {
            _threadId = GetCurrentThreadId();
            var hook = _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero) error = new Win32Exception(Marshal.GetLastWin32Error());
            ready.Set();
            if (hook == IntPtr.Zero) return;
            while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0) { }
            UnhookWindowsHookEx(hook);
        })
        { IsBackground = true, Name = "SonicScrewdriver mouse hook", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
        ready.Wait();
        if (error is not null) { _thread = null; throw error; }
    }

    private void Stop()
    {
        if (_thread is null) return;
        PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        _thread.Join(1000);
        _thread = null;
    }

    private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (nCode >= 0)
            {
                var msg = (int)wParam;
                var vk = ButtonOf(msg, Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam).mouseData);
                if (vk != 0)
                {
                    if (msg is WM_MBUTTONDOWN or WM_XBUTTONDOWN)
                    {
                        if (_chords.TryGetValue(new Hotkey(KeyboardHook.CurrentModifiers(), vk), out var id))
                        {
                            _swallowed.Add(vk);
                            _onPressed(id);
                            return (IntPtr)1;
                        }
                    }
                    else if (_swallowed.Remove(vk)) return (IntPtr)1;
                }
            }
        }
        catch (Exception ex) { ErrorLog.Default.Write("Mouse hook", ex); }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    /// <summary>Pure: the virtual key of the button a mouse message is about, 0 for the others (left, right, wheel, move).</summary>
    internal static int ButtonOf(int message, uint mouseData) => message switch
    {
        WM_MBUTTONDOWN or WM_MBUTTONUP => VkMiddle,
        WM_XBUTTONDOWN or WM_XBUTTONUP => (mouseData >> 16) == 1 ? VkX1 : (mouseData >> 16) == 2 ? VkX2 : 0,
        _ => 0,
    };

    public void Dispose() => Stop();
}

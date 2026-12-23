using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Porta.Interop;

/// <summary>
/// Watches the keyboard system-wide. A Win key press on its own (not part of Win+E, Win+R, etc.)
/// raises <see cref="WinKeyTapped"/> instead of opening the Windows Start menu.
/// It runs on its own thread: Windows holds every key back until the hook answers, so it must never wait for the UI
/// thread, which is busy for a moment while Porta loads. <see cref="WinKeyTapped"/> is raised on that thread.
/// </summary>
internal sealed class KeyboardHook : IDisposable
{
    private readonly Native.LowLevelKeyboardProc _callback; // kept in a field so the GC can't collect it
    private IntPtr _hook;
    private Thread? _thread;
    private uint _threadId;
    private readonly WinKeyState _state = new();

    public event Action? WinKeyTapped;
    public Func<bool> ShouldIntercept { get; set; } = () => true;

    public KeyboardHook() => _callback = OnKey;

    /// <summary>Returns once the hook is in; throws when Windows refuses it.</summary>
    public void Install()
    {
        int error = 0;
        using var installed = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            _threadId = Native.GetCurrentThreadId();
            _hook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _callback, Native.GetModuleHandle(null), 0);
            if (_hook == IntPtr.Zero) error = Marshal.GetLastWin32Error();
            bool failed = _hook == IntPtr.Zero;
            installed.Set();
            if (failed) return;
            Native.WaitForQuitMessage(); // the hook is called from inside this wait
            Native.UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }) { IsBackground = true, Name = "Porta Win key hook", Priority = ThreadPriority.Highest };
        _thread.Start();
        installed.Wait();
        if (_hook == IntPtr.Zero) throw new Win32Exception(error);
    }

    private IntPtr OnKey(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var key = Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(lParam);
            bool injected = (key.flags & Native.LLKHF_INJECTED) != 0;

            if (!injected)
            {
                int msg = (int)wParam;
                bool down = msg is Native.WM_KEYDOWN or Native.WM_SYSKEYDOWN;
                bool up = msg is Native.WM_KEYUP or Native.WM_SYSKEYUP;
                // Only a lone tap's key-up is ever held back; every combination's keys go on to Windows untouched.
                if (_state.OnKey(key.vkCode, down, up, key.time) && ShouldIntercept())
                {
                    // Swallow the real key-up and replay it behind a mask key, so Windows' Start stays closed.
                    Native.SendMaskedWinKeyUp(key.vkCode);
                    WinKeyTapped?.Invoke();
                    return 1;
                }
            }
        }
        return Native.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hook == IntPtr.Zero) return;
        Native.PostQuitTo(_threadId);
        _thread?.Join(2000);
    }
}

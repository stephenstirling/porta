using System.Runtime.InteropServices;
using System.Text;

namespace Porta.Interop;

/// <summary>Win32 functions Porta needs that WinUI doesn't expose.</summary>
internal static class Native
{
    // ---- Mouse hook (clicks outside the menu) ----
    public const int WH_MOUSE_LL = 14;
    public const int WM_LBUTTONDOWN = 0x0201, WM_RBUTTONDOWN = 0x0204, WM_MBUTTONDOWN = 0x0207, WM_XBUTTONDOWN = 0x020B;
    public const int WM_NCLBUTTONDOWN = 0x00A1, WM_NCRBUTTONDOWN = 0x00A4;

    // ---- Keyboard hook ----
    public const int WH_KEYBOARD_LL = 13;
    public const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;
    public const uint VK_LWIN = 0x5B, VK_RWIN = 0x5C;
    public const uint LLKHF_INJECTED = 0x10;

    public delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    public struct KBDLLHOOKSTRUCT
    {
        public uint vkCode, scanCode, flags, time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr GetModuleHandle(string? lpModuleName);

    // ---- SendInput ----
    private const uint INPUT_KEYBOARD = 1, KEYEVENTF_KEYUP = 0x0002;

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public uint type; public InputUnion U; }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    /// <summary>
    /// Sends an unused "mask" key (0xE8) followed by the Win key release.
    /// Windows then thinks the Win key was part of a shortcut and doesn't open its own Start menu.
    /// </summary>
    public static void SendMaskedWinKeyUp(uint winVk)
    {
        var inputs = new INPUT[3];
        inputs[0].type = INPUT_KEYBOARD; inputs[0].U.ki.wVk = 0xE8;
        inputs[1].type = INPUT_KEYBOARD; inputs[1].U.ki.wVk = 0xE8; inputs[1].U.ki.dwFlags = KEYEVENTF_KEYUP;
        inputs[2].type = INPUT_KEYBOARD; inputs[2].U.ki.wVk = (ushort)winVk; inputs[2].U.ki.dwFlags = KEYEVENTF_KEYUP;
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    // ---- A thread that only waits for its hook ----
    [StructLayout(LayoutKind.Sequential)]
    private struct MSG { public IntPtr hwnd; public uint message; public UIntPtr wParam; public IntPtr lParam; public uint time; public POINT pt; }

    [DllImport("user32.dll")] private static extern int GetMessage(out MSG msg, IntPtr hwnd, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint threadId, uint msg, UIntPtr wParam, IntPtr lParam);
    private const uint WM_QUIT = 0x0012;

    /// <summary>Handles this thread's messages until <see cref="PostQuitTo"/>.</summary>
    public static void WaitForQuitMessage() { while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0) { } }
    public static void PostQuitTo(uint threadId) => PostThreadMessage(threadId, WM_QUIT, UIntPtr.Zero, IntPtr.Zero);

    // ---- Windows and monitors ----
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string className, string? window);
    public static bool TaskbarExists() => FindWindow("Shell_TrayWnd", null) != IntPtr.Zero;

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }

    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT pt);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT pt);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool AllowSetForegroundWindow(uint processId);
    [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);
    [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    public const uint MONITOR_DEFAULTTONEAREST = 2;

    /// <summary>Brings a window to the front even when Windows would normally refuse.</summary>
    public static void ForceForeground(IntPtr hwnd)
    {
        var foreground = GetForegroundWindow();
        uint fgThread = GetWindowThreadProcessId(foreground, out _);
        uint ourThread = GetCurrentThreadId();
        if (fgThread != ourThread && fgThread != 0)
        {
            AttachThreadInput(ourThread, fgThread, true);
            SetForegroundWindow(hwnd);
            BringWindowToTop(hwnd);
            AttachThreadInput(ourThread, fgThread, false);
        }
        else
        {
            SetForegroundWindow(hwnd);
        }
    }

    public static double ScaleAtPoint(POINT pt)
    {
        var monitor = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
        return GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1.0;
    }

    // ---- Window frame (Windows 11; ignored on Windows 10) ----
    public const int DWMWA_NCRENDERING_POLICY = 2, DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWA_BORDER_COLOR = 34;

    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
    private const int DWMWA_CLOAKED = 14, DWM_CLOAKED_SHELL = 2;

    /// <summary>Whether the user can really see the window: shown, and not left behind on another virtual desktop. Any thread.</summary>
    public static bool IsOnScreen(IntPtr hwnd) =>
        IsWindowVisible(hwnd) && !(DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && (cloaked & DWM_CLOAKED_SHELL) != 0);

    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>
    /// Windows draws the menu's frame, as for its own menus: smooth rounded corners (Windows' size, 8 px), a thin
    /// border and its soft shadow. Returns the first error code Windows gives, or 0.
    /// </summary>
    public static int UseWindowsFrame(IntPtr hwnd)
    {
        int ncEnabled = 2; // DWMNCRP_ENABLED: Windows draws the frame and shadow
        int result = DwmSetWindowAttribute(hwnd, DWMWA_NCRENDERING_POLICY, ref ncEnabled, sizeof(int));
        int round = 2; // DWMWCP_ROUND
        int corners = DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
        return result != 0 ? result : corners;
    }

    /// <summary>
    /// The border's colour, set outright so Windows' "Show accent colour on title bars and window borders" doesn't turn
    /// it the accent colour; the same when the menu is focused or not. Returns Windows' error code, or 0.
    /// </summary>
    public static int SetBorderColour(IntPtr hwnd, byte red, byte green, byte blue)
    {
        int colourRef = red | (green << 8) | (blue << 16); // COLORREF: 0x00BBGGRR
        return DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref colourRef, sizeof(int));
    }

    // ---- Window styles ----
    private const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
    private const long WS_CAPTION = 0x00C00000, WS_SYSMENU = 0x00080000, WS_THICKFRAME = 0x00040000,
                       WS_MINIMIZEBOX = 0x00020000, WS_MAXIMIZEBOX = 0x00010000;
    private const long WS_EX_TOOLWINDOW = 0x00000080, WS_EX_APPWINDOW = 0x00040000, WS_EX_WINDOWEDGE = 0x00000100;
    private const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_FRAMECHANGED = 0x20;

    [DllImport("user32.dll")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    /// <summary>
    /// Makes the menu a plain tool window: no caption or system menu. Title-bar add-ons (DisplayFusion's title bar
    /// buttons and similar) attach to captioned app windows, so they leave it alone. The sizing frame stays: it is what
    /// makes Windows draw the shadow (the menu still can't be resized). Not WS_EX_NOACTIVATE: the menu must activate to
    /// take typing and to hide when it loses focus.
    /// </summary>
    public static void MakeToolWindow(IntPtr hwnd)
    {
        long style = (long)GetWindowLongPtr(hwnd, GWL_STYLE);
        long newStyle = (style | WS_THICKFRAME) & ~(WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX | WS_MAXIMIZEBOX);
        long ex = (long)GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        long newEx = (ex | WS_EX_TOOLWINDOW) & ~(WS_EX_APPWINDOW | WS_EX_WINDOWEDGE);
        if (newStyle == style && newEx == ex) return;
        SetWindowLongPtr(hwnd, GWL_STYLE, (IntPtr)newStyle);
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, (IntPtr)newEx);
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
    }

    // ---- Window shape ----
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hwnd, ref POINT point);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);

    // ---- Power and session ----
    [DllImport("user32.dll")] public static extern bool LockWorkStation();

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);

    /// <summary>A known folder's path (Program Files, the Start menu...) from its id; null if Windows doesn't know it.</summary>
    public static string? KnownFolderPath(Guid id)
    {
        if (SHGetKnownFolderPath(id, 0, IntPtr.Zero, out var ptr) != 0) return null;
        try { return Marshal.PtrToStringUni(ptr); }
        finally { Marshal.FreeCoTaskMem(ptr); }
    }

    // Switch user: disconnect the current session (it keeps running) and show the sign-in screen.
    public const uint WTS_CURRENT_SESSION = 0xFFFFFFFF;
    [DllImport("wtsapi32.dll", SetLastError = true)]
    public static extern bool WTSDisconnectSession(IntPtr server, uint sessionId, bool wait);
    // Takes and returns BOOLEAN (1 byte), not BOOL (4 bytes): U1 passes each switch, "hibernate: no" above all, and
    // reads the result exactly as Windows gives them; the default 4-byte read could report a failure as success.
    [DllImport("powrprof.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static extern bool SetSuspendState([MarshalAs(UnmanagedType.U1)] bool hibernate,
        [MarshalAs(UnmanagedType.U1)] bool forceCritical, [MarshalAs(UnmanagedType.U1)] bool disableWakeEvent);

    // InitiateShutdownW: restart or shut down, installing waiting updates first. No SHUTDOWN_FORCE_* flag, so apps get asked.
    public const uint SHUTDOWN_RESTART = 0x04, SHUTDOWN_POWEROFF = 0x08, SHUTDOWN_INSTALL_UPDATES = 0x40;
    public const uint SHTDN_REASON_FLAG_PLANNED = 0x80000000, SHTDN_REASON_MAJOR_OPERATINGSYSTEM = 0x00020000, SHTDN_REASON_MINOR_UPGRADE = 0x03;

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern uint InitiateShutdownW(string? machineName, string? message, uint gracePeriod, uint shutdownFlags, uint reason);

    // ExitWindowsEx: fallback when InitiateShutdownW is refused. Can't install updates; needs the same privilege.
    public const uint EWX_REBOOT = 0x02, EWX_POWEROFF = 0x08;

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool ExitWindowsEx(uint flags, uint reason);

    public const uint TOKEN_ADJUST_PRIVILEGES = 0x20, TOKEN_QUERY = 0x08, SE_PRIVILEGE_ENABLED = 0x02;

    // The LUID is two 4-byte halves, not a long: a long would be padded to an 8-byte boundary, making the struct
    // 24 bytes instead of Windows' 16, and AdjustTokenPrivileges would read the wrong privilege (error 1300).
    [StructLayout(LayoutKind.Sequential)]
    public struct TOKEN_PRIVILEGES
    {
        public uint PrivilegeCount;
        public uint LuidLowPart;
        public int LuidHighPart;
        public uint Attributes;
    }

    public const int ERROR_NOT_ALL_ASSIGNED = 1300;

    [DllImport("advapi32.dll", SetLastError = true)]
    public static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool LookupPrivilegeValueW(string? systemName, string name, out long luid);

    [DllImport("advapi32.dll", SetLastError = true)]
    public static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TOKEN_PRIVILEGES newState, uint length, IntPtr previous, IntPtr returnLength);

    [DllImport("kernel32.dll")] public static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr handle);

    // ---- System composition (ClearBackdrop) ----
    // A Windows.UI.Composition compositor needs a Windows.System dispatcher queue on its thread; WinUI's own queue
    // is a different one, so without this "new Compositor()" throws.
    [StructLayout(LayoutKind.Sequential)]
    public struct DispatcherQueueOptions
    {
        public int Size;
        public int ThreadType;    // 2 = DQTYPE_THREAD_CURRENT
        public int ApartmentType; // 2 = DQTAT_COM_STA
    }

    [DllImport("CoreMessaging.dll")]
    public static extern int CreateDispatcherQueueController(DispatcherQueueOptions options, out IntPtr controller);

    // ---- User ----
    [DllImport("secur32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetUserNameEx(int nameFormat, StringBuilder name, ref uint size);

    public static string GetDisplayName()
    {
        uint size = 256;
        var sb = new StringBuilder((int)size);
        // 3 = NameDisplay. Often empty for Microsoft accounts, so fall back to the sign-in name.
        if (GetUserNameEx(3, sb, ref size) && sb.Length > 0) return sb.ToString();
        return Environment.UserName;
    }
}

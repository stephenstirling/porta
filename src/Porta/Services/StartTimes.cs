using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Porta.Services;

/// <summary>
/// "start:" lines in porta.log: how long after Windows launched Porta.exe each step of starting was done, and at
/// sign-in how long Windows took to launch it. Steps before the Win key hook are kept in memory and written after it,
/// so writing the log doesn't hold the hook up.
/// </summary>
public static class StartTimes
{
    private static readonly object Gate = new();
    private static readonly DateTime Launched = LaunchTime();
    private static List<string>? _held = [];

    /// <summary>The step named here is done.</summary>
    public static void Mark(string step)
    {
        var line = StepLine(step, DateTime.Now - Launched);
        lock (Gate)
        {
            if (_held is not null) { _held.Add(line); return; }
        }
        Log.Write(line);
    }

    /// <summary>Writes the steps held so far; later ones are written as they happen.</summary>
    public static void WriteHeld(bool atSignIn)
    {
        List<string>? held;
        lock (Gate) { held = _held; _held = null; }
        if (held is null) return;
        if (atSignIn && SignInTime() is { } signIn) Log.Write(SignInLine(signIn, Launched));
        foreach (var line in held) Log.Write(line);
    }

    public static string StepLine(string step, TimeSpan sinceLaunch) =>
        string.Create(CultureInfo.InvariantCulture, $"start: {sinceLaunch.TotalMilliseconds,5:0} ms  {step}");

    public static string SignInLine(DateTime signIn, DateTime launched) =>
        string.Create(CultureInfo.InvariantCulture,
            $"start: signed in at {signIn:HH:mm:ss.f}, Windows launched Porta at {launched:HH:mm:ss.f} ({(launched - signIn).TotalSeconds:0.0} s later)");

    private static DateTime LaunchTime()
    {
        using var self = Process.GetCurrentProcess();
        return self.StartTime;
    }

    // ---------- When this Windows session was signed in ----------

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WTSINFO
    {
        public int State, SessionId;
        public int IncomingBytes, OutgoingBytes, IncomingFrames, OutgoingFrames, IncomingCompressedBytes, OutgoingCompressedBytes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string WinStationName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 17)] public string Domain;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 21)] public string UserName;
        public long ConnectTime, DisconnectTime, LastInputTime, LogonTime, CurrentTime;
    }

    [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "WTSQuerySessionInformationW")]
    private static extern bool WTSQuerySessionInformation(IntPtr server, int session, int infoClass, out IntPtr buffer, out int bytes);
    [DllImport("wtsapi32.dll")] private static extern void WTSFreeMemory(IntPtr buffer);
    private const int CurrentSession = -1, SessionInfoClass = 24;

    private static DateTime? SignInTime()
    {
        if (!WTSQuerySessionInformation(IntPtr.Zero, CurrentSession, SessionInfoClass, out var buffer, out int bytes)) return null;
        try
        {
            if (bytes < Marshal.SizeOf<WTSINFO>()) return null;
            long time = Marshal.PtrToStructure<WTSINFO>(buffer).LogonTime;
            return time > 0 ? DateTime.FromFileTime(time) : null;
        }
        finally { WTSFreeMemory(buffer); }
    }
}

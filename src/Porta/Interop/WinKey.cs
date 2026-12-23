using System.ComponentModel;
using Porta.Services;

namespace Porta.Interop;

/// <summary>
/// The Win key from the first moment Porta can take it: <see cref="Take"/> runs before any UI is loaded,
/// <see cref="MenuReady"/> once the menu can open. Windows drops the hook by itself when Porta's process ends, however
/// it ends, so a crash while loading brings the normal Start menu back.
/// </summary>
internal static class WinKey
{
    /// <summary>A menu that isn't there after this long isn't coming soon: Windows' Start menu works again until it is.</summary>
    public static readonly TimeSpan LoadingLimit = TimeSpan.FromSeconds(10);

    private static readonly WinKeyWait Wait = new();
    private static KeyboardHook? _hook;
    private static Timer? _limit;
    private static Action? _toggle;

    /// <param name="wanted">"Open Porta with the Win key", asked at every tap.</param>
    public static void Take(Func<bool> wanted)
    {
        var hook = new KeyboardHook { ShouldIntercept = () => Wait.TakesKey && wanted() };
        hook.WinKeyTapped += () => { if (Wait.Tap()) _toggle?.Invoke(); };
        try { hook.Install(); }
        catch (Win32Exception ex)
        {
            Log.Write("Windows refused the Win key hook: " + ex.Message); // the tray icon and Start button still open the menu
            return;
        }
        _hook = hook;
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Release();
        _limit = new Timer(_ =>
        {
            if (Wait.GiveUpLoading())
                Log.Write($"still loading after {LoadingLimit.TotalSeconds:0} s: the Win key opens Windows' Start menu until Porta is ready");
        }, null, LoadingLimit, Timeout.InfiniteTimeSpan);
    }

    /// <summary>From now on a tap calls <paramref name="toggle"/> (on the hook's thread). True when a tap was already waiting.</summary>
    public static bool MenuReady(Action toggle)
    {
        _toggle = toggle;
        _limit?.Dispose();
        return Wait.MenuReady();
    }

    /// <summary>Gives the key back to Windows: Porta is closing or couldn't load.</summary>
    public static void Release()
    {
        Wait.GiveUpLoading();
        _limit?.Dispose();
        Interlocked.Exchange(ref _hook, null)?.Dispose();
    }
}

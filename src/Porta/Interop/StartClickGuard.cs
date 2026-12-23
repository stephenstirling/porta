namespace Porta.Interop;

/// <summary>
/// Makes sure a click on Start that Porta kept from Windows is never simply lost. Each kept click is checked a moment
/// later: when the menu should be open and isn't, the next click goes to Windows unless the menu has opened after all.
/// It makes no Windows calls, so it can be tested. Thread-safe: clicks come from the hook's thread, the rest from the
/// UI thread and the check.
/// </summary>
public sealed class StartClickGuard
{
    /// <summary>How long after a click the menu must be visible.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromMilliseconds(500);

    /// <summary>A touch on the taskbar takes the focus first and becomes a click a moment later, so it can close the menu before it counts as a click.</summary>
    public const int TouchCloseMs = 400;

    private readonly object _gate = new();
    private int _last;    // the newest click, kept or not
    private int _gaveUp;  // this click and older ones came too late to act on
    private bool _handled, _opens; // what the menu did with the newest click
    private bool _letThrough;

    /// <summary>A click on Start: its number when Porta keeps it, or null when it must go to Windows.</summary>
    public int? Take(Func<bool> menuVisible)
    {
        lock (_gate)
        {
            _last++;
            _handled = _opens = false;
            bool pass = _letThrough && !menuVisible();
            _letThrough = false;
            return pass ? null : _last;
        }
    }

    /// <summary>Whether the menu may still act on this click. False once the check took over: a queued click must not close what it opened.</summary>
    public bool StillWanted(int click) { lock (_gate) return click > _gaveUp; }

    /// <summary>Whether no later click on Start followed.</summary>
    public bool IsLatest(int click) { lock (_gate) return click == _last; }

    /// <summary>The menu acted on the click: it opens, or it closes (or stays closed) as it should.</summary>
    public void Handled(int click, bool opens)
    {
        lock (_gate) if (click == _last) { _handled = true; _opens = opens; }
    }

    /// <summary>The user closed the menu, so it isn't missing.</summary>
    public void ClosedOnPurpose()
    {
        lock (_gate) if (_handled) _opens = false;
    }

    /// <summary>True when all is well. False when the menu should be open and isn't: the next click is then let through.</summary>
    public bool Check(int click, bool menuVisible)
    {
        lock (_gate)
        {
            if (click != _last) return true; // the later click has its own check
            if (menuVisible || (_handled && !_opens)) { _letThrough = false; return true; }
            _gaveUp = click;
            _letThrough = true;
            return false;
        }
    }

    /// <summary>
    /// Whether this click on Start is the one that just closed the menu, so it mustn't open it again. For the mouse only
    /// the very same press counts; any other closing a moment earlier must not cost the user a click.
    /// </summary>
    public static bool ClosedTheMenu(uint clickTime, bool touch, uint? closingClickTime, long msSinceFocusClosed) =>
        clickTime == closingClickTime || (touch && msSinceFocusClosed < TouchCloseMs);
}

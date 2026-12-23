namespace Porta.Interop;

/// <summary>
/// What a lone Win tap does while Porta is still starting. The key is taken before the menu exists, so a tap then is
/// remembered and the menu opens once, as soon as it can. If loading takes too long the key goes back to Windows until
/// the menu is ready after all. It makes no Windows calls, so it can be tested. Thread-safe: taps come from the hook's
/// thread, the rest from the UI thread and a timer.
/// </summary>
public sealed class WinKeyWait
{
    private enum State { Loading, Ready, GivenBack }

    private readonly object _gate = new();
    private State _state = State.Loading;
    private bool _tapped;

    /// <summary>Whether a tap is Porta's. False means Windows gets the key untouched and opens its own Start menu.</summary>
    public bool TakesKey { get { lock (_gate) return _state != State.GivenBack; } }

    /// <summary>A lone tap Porta took. True when the menu can open or close now; false while loading, when it is remembered.</summary>
    public bool Tap()
    {
        lock (_gate)
        {
            if (_state == State.Loading) _tapped = true;
            return _state == State.Ready;
        }
    }

    /// <summary>The menu exists. True when a tap is waiting for it; several impatient taps still open it only once.</summary>
    public bool MenuReady()
    {
        lock (_gate)
        {
            bool open = _tapped;
            _tapped = false;
            _state = State.Ready;
            return open;
        }
    }

    /// <summary>Loading failed or takes too long: Windows gets the key back and a waiting tap is forgotten. False when the menu was ready first.</summary>
    public bool GiveUpLoading()
    {
        lock (_gate)
        {
            if (_state != State.Loading) return false;
            _tapped = false;
            _state = State.GivenBack;
            return true;
        }
    }
}

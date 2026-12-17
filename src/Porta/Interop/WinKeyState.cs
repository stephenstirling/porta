namespace Porta.Interop;

/// <summary>
/// Decides, key by key, whether a Win key press was a lone tap (which opens Porta) or part of a combination such as
/// Win+E, Win+Shift+S or Win+1 (which stays Windows' own). It makes no Windows calls, so it can be tested.
/// </summary>
public sealed class WinKeyState
{
    public const uint LeftWin = 0x5B, RightWin = 0x5C;

    /// <summary>
    /// A Win press this long after the last Win key event is a fresh press. Win+L locks the PC before the Win key-up
    /// reaches Porta; without this, the first tap after unlocking would be taken as the end of that old combination.
    /// Holding Win repeats its key-down every few dozen milliseconds (after at most a second), well inside this.
    /// </summary>
    public const uint StaleAfterMs = 1500;

    private bool _down, _usedInShortcut;
    private uint _lastWinAt;

    /// <summary>
    /// Feeds one key event (a real one, not one Porta sent). True when it's the key-up that ends a lone Win tap;
    /// every other key that goes down while Win is held makes the press a combination, left to Windows.
    /// </summary>
    public bool OnKey(uint vk, bool down, bool up, uint timeMs)
    {
        bool isWin = vk is LeftWin or RightWin;
        if (isWin && down)
        {
            if (!_down || unchecked(timeMs - _lastWinAt) > StaleAfterMs)
            {
                _down = true;
                _usedInShortcut = false;
            }
            _lastWinAt = timeMs;
            return false;
        }
        if (isWin && up)
        {
            bool tapped = _down && !_usedInShortcut;
            _down = false;
            _lastWinAt = timeMs;
            return tapped;
        }
        if (down && _down) _usedInShortcut = true; // Win+something: leave it to Windows
        return false;
    }
}

using System.Runtime.CompilerServices;
using Porta.Interop;
using Xunit;

namespace Porta.Tests;

/// <summary>A lone Win tap opens Porta; every Win key combination stays Windows' own.</summary>
public sealed class WinKeyTests
{
    private const uint Win = WinKeyState.LeftWin, Shift = 0x10, Ctrl = 0x11;

    /// <summary>Plays key events 10 ms apart: +key is a press, -key a release. True if any of them opened Porta.</summary>
    private static bool OpensPorta(WinKeyState state, ref uint time, params (bool Down, uint Key)[] events)
    {
        bool opened = false;
        foreach (var (down, key) in events)
        {
            time += 10;
            opened |= state.OnKey(key, down, !down, time);
        }
        return opened;
    }

    private static (bool, uint) P(uint key) => (true, key);
    private static (bool, uint) R(uint key) => (false, key);

    public static TheoryData<string, uint> Combinations => new()
    {
        { "Win+E", 'E' }, { "Win+R", 'R' }, { "Win+D", 'D' }, { "Win+L", 'L' }, { "Win+I", 'I' }, { "Win+S", 'S' },
        { "Win+V", 'V' }, { "Win+X", 'X' }, { "Win+Tab", 0x09 },
        { "Win+Left", 0x25 }, { "Win+Up", 0x26 }, { "Win+Right", 0x27 }, { "Win+Down", 0x28 },
        { "Win+1", '1' }, { "Win+5", '5' }, { "Win+0", '0' }, { "Win+period", 0xBE },
    };

    [Theory]
    [MemberData(nameof(Combinations))]
    public void Win_combinations_pass_through_to_Windows_and_never_open_Porta(string name, uint key)
    {
        var state = new WinKeyState();
        uint t = 1000;
        Assert.False(OpensPorta(state, ref t, P(Win), P(key), R(key), R(Win)), name);
        Assert.False(OpensPorta(state, ref t, P(Win), P(key), R(Win), R(key)), name + ", Win let go first");
        Assert.False(OpensPorta(state, ref t, P(WinKeyState.RightWin), P(key), R(key), R(WinKeyState.RightWin)), name + " with the right Win key");
        // A lone tap straight after still opens Porta.
        Assert.True(OpensPorta(state, ref t, P(Win), R(Win)), "lone tap after " + name);
    }

    [Fact]
    public void Win_Shift_S_and_other_three_key_combinations_pass_through()
    {
        var state = new WinKeyState();
        uint t = 1000;
        Assert.False(OpensPorta(state, ref t, P(Win), P(Shift), P('S'), R('S'), R(Shift), R(Win)));
        Assert.False(OpensPorta(state, ref t, P(Shift), P(Win), P('S'), R('S'), R(Win), R(Shift)));   // Shift first
        Assert.False(OpensPorta(state, ref t, P(Ctrl), P(Win), P(0x27), R(0x27), R(Win), R(Ctrl)));   // Ctrl+Win+Right
        Assert.False(OpensPorta(state, ref t, P(Win), P(Shift), R(Shift), R(Win)));                   // Win+Shift alone
    }

    [Fact]
    public void A_lone_tap_opens_Porta_even_when_held_and_repeating()
    {
        var state = new WinKeyState();
        uint t = 1000;
        Assert.True(OpensPorta(state, ref t, P(Win), R(Win)));
        // Held for a while: Windows repeats the key-down, which mustn't be taken as a combination.
        Assert.True(OpensPorta(state, ref t, P(Win), P(Win), P(Win), P(Win), R(Win)));
        // A key released (not pressed) while Win is down was pressed before it: still a lone tap.
        Assert.True(OpensPorta(state, ref t, P(Win), R('E'), R(Win)));
    }

    [Fact]
    public void After_Win_L_locks_the_PC_the_first_tap_opens_Porta()
    {
        var state = new WinKeyState();
        uint t = 1000;
        // Win+L: the PC locks, and Windows never passes the key-ups on to Porta.
        Assert.False(OpensPorta(state, ref t, P(Win), P('L')));
        t += 60_000; // unlocked a minute later
        Assert.True(OpensPorta(state, ref t, P(Win), R(Win)));
    }

    [Fact]
    public void Only_a_lone_tap_key_up_is_held_back_and_everything_else_goes_on_to_Windows()
    {
        var hook = File.ReadAllText(Path.Combine(Path.GetDirectoryName(Here())!, "..", "Porta", "Interop", "KeyboardHook.cs"));
        Assert.Contains("if (_state.OnKey(key.vkCode, down, up, key.time) && ShouldIntercept())", hook);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(hook, @"return 1;"));
        Assert.Contains("return Native.CallNextHookEx(_hook, nCode, wParam, lParam);", hook);
    }

    private static string Here([CallerFilePath] string path = "") => path;
}

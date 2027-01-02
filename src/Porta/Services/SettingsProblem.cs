using System.Runtime.InteropServices;

namespace Porta.Services;

/// <summary>
/// The message when Porta's settings are there but can't be read. Shown before Porta takes the Win key, so Windows' own Start
/// menu works meanwhile, and drawn by Windows: Porta's own windows need the settings.
/// </summary>
public static class SettingsProblem
{
    public enum Choice { Close, TryAgain = 101, WithoutSettings = 102 }

    public const string TryAgainText = "Try again", WithoutSettingsText = "Start without my settings this time";

    /// <summary>Loads the settings, asking the user for as long as they can't be read. False: Porta stays closed.</summary>
    public static bool Load(SettingsStore settings) => Load(settings, Ask, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(1));

    public static bool Load(SettingsStore settings, Func<Exception, bool, Choice> ask, TimeSpan patience, TimeSpan patienceAgain)
    {
        for (bool again = false; ; again = true)
        {
            try
            {
                settings.Load(again ? patienceAgain : patience);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                var choice = ask(ex, again);
                Log.Write("the settings can't be read, the answer to the message: " + choice);
                if (choice == Choice.TryAgain) continue;
                if (choice != Choice.WithoutSettings) return false;
                settings.StartWithoutSettings();
                return true;
            }
        }
    }

    public static string Why(Exception ex) => ex switch
    {
        UnauthorizedAccessException => "Windows doesn't let Porta open the file they are in.",
        _ when (ex.HResult & 0xFFFF) is 32 or 33 => "Another program is using the file they are in, such as a virus scanner or a backup.", // sharing or lock violation
        _ => "Windows couldn't read the file they are in. There may be a problem with the disk.",
    };

    private static Choice Ask(Exception ex, bool again)
    {
        // Integra may close Porta for an update meanwhile. Nothing is open or unsaved yet, so Porta just ends.
        using var _ = Cli.EndOnQuit();
        var buttons = new[]
        {
            new Button { Id = (int)Choice.TryAgain, Text = TryAgainText },
            new Button { Id = (int)Choice.WithoutSettings, Text = WithoutSettingsText + "\nPorta uses its standard settings. Changes aren't saved, and your own settings and pins stay as they are." },
        };
        int size = Marshal.SizeOf<Button>();
        var list = Marshal.AllocHGlobal(size * buttons.Length);
        try
        {
            for (int i = 0; i < buttons.Length; i++) Marshal.StructureToPtr(buttons[i], list + i * size, false);
            Callback callback = OnTop;
            var config = new Config
            {
                Size = (uint)Marshal.SizeOf<Config>(),
                Flags = 0x8 | 0x10, // closes with Esc or X; the buttons as links with an explanation
                Title = "Porta",
                MainIcon = 0xFFFF, // warning
                Instruction = again ? "Porta still can't read your settings" : "Porta can't read your settings",
                Content = Why(ex) + "\n\nIf you close this message, Porta stays closed and Windows' own Start menu works.",
                ButtonCount = (uint)buttons.Length,
                Buttons = list,
                DefaultButton = (int)Choice.TryAgain,
                Callback = Marshal.GetFunctionPointerForDelegate(callback),
            };
            int error = TaskDialogIndirect(in config, out int pressed, 0, 0);
            GC.KeepAlive(callback);
            if (error != 0) Log.Write($"couldn't show the message about the settings: error 0x{error:X8}");
            return pressed is (int)Choice.TryAgain or (int)Choice.WithoutSettings ? (Choice)pressed : Choice.Close;
        }
        finally
        {
            for (int i = 0; i < buttons.Length; i++) Marshal.DestroyStructure<Button>(list + i * size);
            Marshal.FreeHGlobal(list);
        }
    }

    /// <summary>At sign-in other windows open at the same time, and this one must not end up behind them.</summary>
    private static int OnTop(nint window, uint what, nint w, nint l, nint data)
    {
        if (what == 0) SetWindowPos(window, -1, 0, 0, 0, 0, 0x1 | 0x2); // created: on top, same place and size
        return 0;
    }

    private delegate int Callback(nint window, uint what, nint w, nint l, nint data);

    [StructLayout(LayoutKind.Sequential, Pack = 1, CharSet = CharSet.Unicode)]
    private struct Button
    {
        public int Id;
        [MarshalAs(UnmanagedType.LPWStr)] public string Text;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1, CharSet = CharSet.Unicode)]
    private struct Config
    {
        public uint Size;
        public nint Parent, Instance;
        public int Flags, CommonButtons;
        [MarshalAs(UnmanagedType.LPWStr)] public string Title;
        public nint MainIcon;
        [MarshalAs(UnmanagedType.LPWStr)] public string Instruction;
        [MarshalAs(UnmanagedType.LPWStr)] public string Content;
        public uint ButtonCount;
        public nint Buttons;
        public int DefaultButton;
        public uint RadioCount;
        public nint Radios;
        public int DefaultRadio;
        public nint Verification, Expanded, ExpandedControl, CollapsedControl, FooterIcon, Footer, Callback, CallbackData;
        public uint Width;
    }

    // In version 6 of the common controls, which app.manifest asks for.
    [DllImport("comctl32.dll", CharSet = CharSet.Unicode)]
    private static extern int TaskDialogIndirect(in Config config, out int button, nint radio, nint verification);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
}

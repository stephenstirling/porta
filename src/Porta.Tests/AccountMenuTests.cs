using System.Runtime.CompilerServices;
using Xunit;

namespace Porta.Tests;

/// <summary>The profile photo opens an account menu: Lock, Sign out (asked first), Switch user, Change account settings.</summary>
public sealed class AccountMenuTests
{
    private static string Source(string relative, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "Porta", relative)).Replace("\r\n", "\n");

    [Fact]
    public void The_photo_is_a_button_with_the_four_account_items()
    {
        var xaml = Source("MenuWindow.xaml");
        var button = xaml[xaml.IndexOf("<Button x:Name=\"AccountButton\"", StringComparison.Ordinal)..];
        button = button[..button.IndexOf("</Button>", StringComparison.Ordinal)];

        // A real button: Tab reaches it, Enter or Space opens the menu, and screen readers hear its name.
        Assert.Contains("AutomationProperties.Name=\"Account options\"", button);
        Assert.Contains("<PersonPicture x:Name=\"Avatar\"", button);
        string[] items = ["Text=\"Lock\" Click=\"Lock_Click\"", "Text=\"Sign out\" Click=\"AccountSignOut_Click\"",
                          "Text=\"Switch user\" Click=\"SwitchUser_Click\"", "Text=\"Change account settings\" Click=\"AccountSettings_Click\""];
        var at = items.Select(i => button.IndexOf(i, StringComparison.Ordinal)).ToList();
        Assert.All(at, i => Assert.True(i > 0));
        Assert.Equal(at.Order(), at); // in that order

        // The name the screen reader hears includes the account's name.
        Assert.Contains("AutomationProperties.SetName(AccountButton, $\"Account options for {name}\");", Source("MenuWindow.xaml.cs"));
    }

    [Fact]
    public void Sign_out_asks_first_and_only_signs_out_on_yes()
    {
        var code = Source("MenuWindow.xaml.cs");
        var handler = code[code.IndexOf("private async void AccountSignOut_Click", StringComparison.Ordinal)..];
        handler = handler[..handler.IndexOf("\n    }\n", StringComparison.Ordinal)];
        int ask = handler.IndexOf("await _confirmDialog.ShowAsync()", StringComparison.Ordinal);
        int check = handler.IndexOf("if (answer != ContentDialogResult.Primary) return;", StringComparison.Ordinal);
        int signOut = handler.IndexOf("Launcher.SignOut();", StringComparison.Ordinal);
        Assert.True(ask > 0 && ask < check && check < signOut);
        Assert.Contains("DefaultButton = ContentDialogButton.Close", handler); // Enter on the question means Cancel
    }

    [Fact]
    public void Switch_user_and_account_settings_use_Windows_own_ways()
    {
        var launcher = Source(Path.Combine("Services", "Launcher.cs"));
        Assert.Contains("Native.WTSDisconnectSession(IntPtr.Zero, Native.WTS_CURRENT_SESSION, false)", launcher);
        Assert.Contains("\"ms-settings:yourinfo\"", launcher);
        Assert.Contains("[DllImport(\"wtsapi32.dll\", SetLastError = true)]", Source(Path.Combine("Interop", "Native.cs")));
    }
}

using System.Diagnostics;
using System.Text.Json;
using Porta.Models;

namespace Porta.Services;

/// <summary>
/// The pins from Windows' own Start menu, offered once on Porta's first start. Windows' documented Export-StartLayout
/// writes them as JSON ("pinnedList": Store app ids, desktop app ids and shortcut paths), in their order.
/// </summary>
public static class WindowsPins
{
    /// <summary>The installed apps for Windows' pins, in Windows' order. Pins that can't be found are skipped.</summary>
    public static List<AppEntry> Match(string json, IReadOnlyList<AppEntry> apps, Func<string, string>? expand = null)
    {
        expand ??= Environment.ExpandEnvironmentVariables;
        var found = new List<AppEntry>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("pinnedList", out var list) || list.ValueKind != JsonValueKind.Array) return found;
            foreach (var pin in list.EnumerateArray())
            {
                if (pin.ValueKind != JsonValueKind.Object) continue;
                AppEntry? app = null;
                if (Text(pin, "packagedAppId") is { } packaged) app = ById(apps, packaged);
                else if (Text(pin, "desktopAppId") is { } desktop) app = ById(apps, desktop);
                else if (Text(pin, "desktopAppLink") is { } link)
                {
                    // A shortcut in the Start menu folders: its app has the shortcut's name.
                    var name = Path.GetFileNameWithoutExtension(expand(link));
                    app = apps.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                }
                if (app is not null && !found.Any(a => a.Id.Equals(app.Id, StringComparison.OrdinalIgnoreCase))) found.Add(app);
            }
        }
        catch (JsonException) { }
        return found;
    }

    /// <summary>Asks Windows for its Start pins (Export-StartLayout, into a temporary file). Null if Windows won't say.</summary>
    public static async Task<string?> ExportAsync()
    {
        var file = Path.Combine(Path.GetTempPath(), $"porta-start-layout-{Environment.ProcessId}.json");
        try
        {
            var start = new ProcessStartInfo("powershell.exe",
                $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"Export-StartLayout -Path '{file}'\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
            };
            using var process = Process.Start(start);
            if (process is null) return null;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            await process.WaitForExitAsync(timeout.Token);
            return process.ExitCode == 0 && File.Exists(file) ? await File.ReadAllTextAsync(file) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException
                                       or System.ComponentModel.Win32Exception)
        {
            Log.Write("couldn't read Windows' Start pins: " + ex.Message);
            return null;
        }
        finally
        {
            try { File.Delete(file); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private static string? Text(JsonElement pin, string name) =>
        pin.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } s ? s : null;

    private static AppEntry? ById(IReadOnlyList<AppEntry> apps, string id) =>
        apps.FirstOrDefault(a => a.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
}

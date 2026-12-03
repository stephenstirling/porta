using System.Diagnostics;

namespace Porta.Services;

/// <summary>
/// Porta's diagnostics log, %LOCALAPPDATA%\Porta\porta.log: why an online lookup, a picture or the Start button hook
/// didn't work, which Porta otherwise keeps quiet about. Local only, never sent anywhere. Holds what went wrong and
/// the web address or file involved, never search text typed into the menu. Capped at 1 MB; the previous file is
/// kept as porta.old.log. Thread-safe; a write that fails is dropped.
/// </summary>
public static class Log
{
    private const long MaxBytes = 1024 * 1024;
    private static readonly object Gate = new();
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Porta");
    public static string FilePath { get; } = Path.Combine(Folder, "porta.log");

    public static void Write(string message)
    {
        Debug.WriteLine("Porta: " + message);
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Folder);
                var info = new FileInfo(FilePath);
                if (info.Exists && info.Length > MaxBytes)
                    File.Move(FilePath, Path.Combine(Folder, "porta.old.log"), overwrite: true);
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Diagnostics must never get in the way.
        }
    }
}

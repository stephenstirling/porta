namespace Porta.Services;

/// <summary>Where Porta keeps its files: %LOCALAPPDATA%\Porta. Tests point it elsewhere before anything else runs, so they never touch the user's own.</summary>
public static class PortaFolder
{
    public static string Path { get; set; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Porta");

    public static string File(params string[] names) => System.IO.Path.Combine([Path, .. names]);
}

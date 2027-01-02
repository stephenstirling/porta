using System.Runtime.CompilerServices;
using Porta.Services;

namespace Porta.Tests;

internal static class TestFolder
{
    /// <summary>Before any test: Porta's log and other files go to a folder of their own, never the one of the Porta installed on this PC.</summary>
    [ModuleInitializer]
    internal static void Use()
    {
        var folder = Directory.CreateTempSubdirectory("porta-tests-").FullName;
        PortaFolder.Path = folder;
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { Directory.Delete(folder, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        };
    }
}

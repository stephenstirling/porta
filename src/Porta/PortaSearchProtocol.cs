using Microsoft.Win32;
using Microsoft.Windows.AppLifecycle;
using Windows.ApplicationModel.Activation;

namespace Porta;

/// <summary>
/// A local URI entry point so other Stirling apps can hand a query to Porta without knowing its install path.
/// The query uses Porta's normal search pipeline: apps, games, tools, recent files, Ocula people, Wikipedia
/// and the configured web-search row.
/// </summary>
internal static class PortaSearchProtocol
{
    public const string Scheme = "stirling-porta";

    public static void Register()
    {
        var executable = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executable)) return;

        using var protocol = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + Scheme);
        if (protocol is null) return;
        protocol.SetValue("", "URL:Porta search protocol");
        protocol.SetValue("URL Protocol", "");
        using var command = protocol.CreateSubKey(@"shell\open\command");
        command?.SetValue("", "\"" + executable + "\" \"%1\"");
    }

    public static string? QueryFromArguments(string[] args)
    {
        foreach (var argument in args)
            if (QueryFromUriText(argument) is { Length: > 0 } query) return query;
        return null;
    }

    public static string? QueryFromActivation(AppActivationArguments activation)
    {
        if (activation.Data is ProtocolActivatedEventArgs protocol)
            return QueryFromUri(protocol.Uri);
        if (activation.Data is LaunchActivatedEventArgs launch)
            return QueryFromArguments([launch.Arguments]);
        return null;
    }

    private static string? QueryFromUriText(string value)
    {
        value = value.Trim().Trim('"');
        return Uri.TryCreate(value, UriKind.Absolute, out var uri) ? QueryFromUri(uri) : null;
    }

    private static string? QueryFromUri(Uri uri)
    {
        if (!uri.Scheme.Equals(Scheme, StringComparison.OrdinalIgnoreCase)
            || !uri.Host.Equals("search", StringComparison.OrdinalIgnoreCase)) return null;

        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            if (parts.Length == 2 && Uri.UnescapeDataString(parts[0]).Equals("q", StringComparison.OrdinalIgnoreCase))
            {
                var query = Uri.UnescapeDataString(parts[1]).Trim();
                return query.Length is > 0 and <= 256 ? query : null;
            }
        }
        return null;
    }
}

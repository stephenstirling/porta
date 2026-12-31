using System.Globalization;
using System.Text.RegularExpressions;

namespace Porta.Services;

/// <summary>What a search is, which decides where Porta looks for it.</summary>
public enum SearchKind
{
    /// <summary>Everything that is switched on, online searches included.</summary>
    Normal,
    /// <summary>"&gt; notepad": run it.</summary>
    Command,
    /// <summary>A file or folder path, whole or still being typed: only the PC is asked.</summary>
    Path,
    /// <summary>Other words with a path in them, such as an error message: apps and files on the PC, nothing online.</summary>
    LocalOnly,
    /// <summary>"?" and a path: one row that opens a web search, and nothing is sent before it is used.</summary>
    WebOnly,
}

/// <summary>
/// The one place that decides whether typed text may leave the PC. A path can hold names, projects and customers, so it
/// goes to no online search, also not half typed. When in doubt the answer is no: any backslash is enough.
/// </summary>
public static partial class SearchText
{
    public const char WebPrefix = '?';

    public static SearchKind KindOf(string? text)
    {
        var typed = Clean(text);
        if (CommandRunner.IsCommand(typed)) return SearchKind.Command;
        if (typed.StartsWith(WebPrefix)) return HasPath(typed[1..]) ? SearchKind.WebOnly : SearchKind.Normal;
        if (Unquote(typed) is { } path && PathStart().IsMatch(path)) return SearchKind.Path;
        return HasPath(typed) ? SearchKind.LocalOnly : SearchKind.Normal;
    }

    /// <summary>Whether an online search may be asked for this while it is typed, or offered for it.</summary>
    public static bool MayGoOnline(string? text) => KindOf(text) == SearchKind.Normal;

    /// <summary>What a "?" search looks for.</summary>
    public static string WebTerm(string text) => Clean(text).TrimStart(WebPrefix).Trim();

    /// <summary>
    /// The text as a part of a web address. Every online search builds its address with this, so a path that got as far
    /// as here still isn't sent. <paramref name="asked"/>: the person put "?" in front and chose the row.
    /// </summary>
    public static string ForWeb(string text, bool asked = false) =>
        asked || MayGoOnline(text) ? Uri.EscapeDataString(text.Trim()) : throw new InvalidOperationException("A path is never sent to an online search.");

    /// <summary>Without the invisible marks that Windows' Properties window copies along with a path, and curly quotes made straight.</summary>
    public static string Clean(string? text) =>
        string.Concat((text ?? "").Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.Format)).Replace('“', '"').Replace('”', '"').Trim();

    /// <summary>The text without quotes around it; null when something follows the closing quote.</summary>
    internal static string? Unquote(string typed)
    {
        if (!typed.StartsWith('"')) return typed;
        int end = typed.IndexOf('"', 1);
        if (end < 0) return typed[1..].TrimStart();
        return end == typed.Length - 1 ? typed[1..end].Trim() : null;
    }

    private static bool HasPath(string typed) =>
        typed.Contains('\\') || PathInside().IsMatch(typed) || Unquote(typed.Trim()) is { } path && PathStart().IsMatch(path);

    // C:  C:\  \\server  //server  %APPDATA (also before its last %)  ~  ~\  shell:  file:
    [GeneratedRegex(@"^([A-Za-z]:$|[A-Za-z]:[\\/]|\\|//|%[A-Za-z_][^%\s]*(%.*)?$|~$|~[\\/]|shell:|file:)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PathStart();

    // Also "C:Users", with the slash forgotten. The same, somewhere among other words. "https://" is not one: a letter comes before its "s:/".
    [GeneratedRegex(@"^""?[A-Za-z]:\S|(^|[^A-Za-z0-9])[A-Za-z]:/|(^|[\s""'(\[<=])(~/|//\S|shell:|file:)|%[A-Za-z_][^%\s]*%", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PathInside();
}

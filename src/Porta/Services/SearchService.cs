using System.Globalization;
using System.Text;
using Porta.Models;

namespace Porta.Services;

/// <summary>
/// Ranks apps against what the user typed. Forgiving on purpose: "vsc" finds Visual Studio Code,
/// "calc" finds Calculator, "code visual" finds Visual Studio Code, "pokemon" finds Pokémon, and one typo
/// ("calculater") still matches.
/// </summary>
public static class SearchService
{
    private static readonly char[] WordBreaks = [' ', '-', '_', '.', '(', ')'];

    /// <summary>
    /// Shorthands and other words people type for an app. Keys are what's typed (lower case);
    /// values are app names as Windows lists them. A synonym match ranks just below an exact name.
    /// </summary>
    private static readonly Dictionary<string, string[]> Synonyms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["rdp"] = ["Remote Desktop Connection", "Windows App", "Remote Desktop"],
        ["mstsc"] = ["Remote Desktop Connection"],
        ["remote desktop"] = ["Remote Desktop Connection", "Windows App"],
        ["cmd"] = ["Command Prompt"],
        ["terminal"] = ["Terminal", "Windows Terminal", "Command Prompt"],
        ["powershell"] = ["Windows PowerShell", "PowerShell"],
        ["taskmgr"] = ["Task Manager"],
        ["regedit"] = ["Registry Editor"],
        ["control"] = ["Control Panel"],
        ["devmgmt"] = ["Device Manager"],
        ["services"] = ["Services"],
        ["snip"] = ["Capta", "Snipping Tool"],
        ["screenshot"] = ["Capta", "Snipping Tool"],
        ["browser"] = ["Google Chrome", "Microsoft Edge", "Firefox"],
        ["text editor"] = ["Notepad", "Visual Studio Code"],
        ["photo viewer"] = ["Photos"],
        ["email"] = ["Outlook", "Mail"],
        ["calc"] = ["Calculator"],
        ["vscode"] = ["Visual Studio Code"],
        ["vs code"] = ["Visual Studio Code"],
        ["explorer"] = ["File Explorer"],
        ["files"] = ["File Explorer"],
        ["store"] = ["Microsoft Store"],
    };

    /// <summary>
    /// Best matches first. <paramref name="usageBoost"/> (an app id to points, see <see cref="AppUsage"/>) lifts apps
    /// the person opens often among the real matches; it is not added to weak ones (letters picked out, a typo).
    /// </summary>
    public static List<AppEntry> Rank(IEnumerable<AppEntry> apps, string query, int max = 8, Func<string, int>? usageBoost = null)
    {
        query = query.Trim();
        if (query.Length == 0) return [];
        Synonyms.TryGetValue(query, out var synonymTargets);

        return apps
            .Select(a => (App: a, Score: Math.Max(Score(a.Name, query), SynonymScore(a.Name, synonymTargets))))
            .Select(x => (x.App, Score: x.Score >= StrongMatch && usageBoost is not null ? x.Score + usageBoost(x.App.Id) : x.Score))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.App.Name.Length)
            .Take(max)
            .Select(x => x.App)
            .ToList();
    }

    /// <summary>The weakest score that is a real match: a part of the name, not letters picked out or a typo.</summary>
    public const int StrongMatch = 400;

    private static int SynonymScore(string name, string[]? targets)
    {
        if (targets is null) return 0;
        var i = Array.FindIndex(targets, t => t.Equals(name, StringComparison.OrdinalIgnoreCase));
        return i < 0 ? 0 : 950 - i; // keep the list's order of preference
    }

    public static int Score(string name, string query)
    {
        var n = Fold(name);
        var q = Fold(query.Trim());
        if (q.Length == 0) return 0;

        if (n == q) return 1000;
        if (n.StartsWith(q)) return 900 - Math.Min(n.Length - q.Length, 100);

        var words = n.Split(WordBreaks, StringSplitOptions.RemoveEmptyEntries);
        if (words.Any(w => w.StartsWith(q))) return 750;

        if (q.Length > 1 && words.Length > 1)
        {
            var initials = string.Concat(words.Select(w => w[0]));
            if (initials.StartsWith(q)) return 650;
        }

        // Every typed word starts a different word of the name, in any order: "vis code", "code visual".
        var queryWords = q.Split(WordBreaks, StringSplitOptions.RemoveEmptyEntries);
        if (queryWords.Length > 1 && EachStartsAWord(queryWords, words)) return 600;

        int index = n.IndexOf(q, StringComparison.Ordinal);
        if (index >= 0) return 500 - index;

        // Letters in order with a few gaps, starting at a word start: "phts" -> "Photos".
        // Not letters picked from across the whole name ("note" must not match "coNtrOl cenTEr").
        int gaps = InOrderGaps(n, q);
        if (gaps >= 0) return 300 - gaps * 15;

        // One typo against the start of any word. Short queries are too ambiguous ("calc" vs "cali").
        if (q.Length >= 5)
        {
            foreach (var w in words)
            {
                var head = w.Length > q.Length ? w[..q.Length] : w;
                if (Distance(head, q) <= 1) return 150;
            }
        }

        return 0;
    }

    /// <summary>
    /// Lower case without accents, so "pokemon" matches "Pokémon" and "cafe" matches "Café". Letters with no accent to
    /// strip that people type as plain letters (ø, æ, ß, ł) are spelled out.
    /// </summary>
    public static string Fold(string text)
    {
        var decomposed = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var folded = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            folded.Append(c switch
            {
                'ø' => "o",
                'æ' => "ae",
                'œ' => "oe",
                'ß' => "ss",
                'ł' => "l",
                'đ' => "d",
                _ => c.ToString(),
            });
        }
        return folded.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>Each query word is the start of its own name word; one name word can't answer two query words.</summary>
    private static bool EachStartsAWord(string[] queryWords, string[] nameWords)
    {
        var used = new bool[nameWords.Length];
        // Longest first, so a short word can't take the name word a longer one needs.
        foreach (var qw in queryWords.OrderByDescending(w => w.Length))
        {
            var at = -1;
            for (var i = 0; i < nameWords.Length && at < 0; i++)
                if (!used[i] && nameWords[i].StartsWith(qw, StringComparison.Ordinal)) at = i;
            if (at < 0) return false;
            used[at] = true;
        }
        return true;
    }

    /// <summary>
    /// Fewest skipped letters when the query's letters appear in order from the start of a word,
    /// or -1 if they don't, or only with more than <c>query.Length - 1</c> skips.
    /// </summary>
    private static int InOrderGaps(string name, string query)
    {
        if (query.Length < 2) return -1;
        int best = -1;
        for (int start = 0; start < name.Length; start++)
        {
            bool wordStart = start == 0 || Array.IndexOf(WordBreaks, name[start - 1]) >= 0;
            if (!wordStart || name[start] != query[0]) continue;

            int qi = 1, gaps = 0, last = start;
            for (int i = start + 1; i < name.Length && qi < query.Length; i++)
            {
                if (name[i] != query[qi]) continue;
                gaps += i - last - 1;
                last = i;
                qi++;
            }
            if (qi == query.Length && gaps <= query.Length - 1 && (best < 0 || gaps < best)) best = gaps;
        }
        return best;
    }

    private static int Distance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) d[0, j] = j;
        for (int i = 1; i <= a.Length; i++)
            for (int j = 1; j <= b.Length; j++)
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
        return d[a.Length, b.Length];
    }
}

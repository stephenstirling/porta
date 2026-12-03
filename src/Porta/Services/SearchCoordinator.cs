namespace Porta.Services;

/// <summary>
/// Shared, deterministic ranking for local search providers. Providers supply their own labels,
/// aliases and identity rules; matching and duplicate suppression stay consistent.
/// </summary>
public static class SearchCoordinator
{
    /// <summary>
    /// Ranks candidates using the same forgiving matcher across providers. Candidates with the same
    /// non-empty identity are collapsed after ranking, so the strongest representation wins.
    /// </summary>
    public static List<T> Rank<T>(
        IEnumerable<T> candidates,
        string query,
        Func<T, string> name,
        int max = 8,
        Func<T, IEnumerable<string>>? aliases = null,
        Func<T, int>? additionalScore = null,
        Func<T, string?>? identity = null,
        Func<T, int>? usageBoost = null)
    {
        query = query.Trim();
        if (query.Length == 0 || max <= 0) return [];

        var ranked = candidates
            .Select((item, index) =>
            {
                var labelScore = SearchService.Score(name(item), query);
                var aliasScore = aliases is null
                    ? 0
                    : aliases(item).Where(a => !string.IsNullOrWhiteSpace(a))
                        .Select(a => SearchService.Score(a, query)).DefaultIfEmpty().Max();
                var score = Math.Max(Math.Max(labelScore, aliasScore), additionalScore?.Invoke(item) ?? 0);
                if (score >= SearchService.StrongMatch && usageBoost is not null)
                    score += usageBoost(item);
                return (Item: item, Name: name(item), Score: score, Index: index, Identity: identity?.Invoke(item));
            })
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Name.Length)
            .ThenBy(x => x.Index);

        var results = new List<T>(Math.Min(max, 16));
        var seen = identity is null ? null : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var match in ranked)
        {
            if (seen is not null && !string.IsNullOrWhiteSpace(match.Identity) && !seen.Add(match.Identity))
                continue;
            results.Add(match.Item);
            if (results.Count == max) break;
        }

        return results;
    }
}

using Microsoft.Data.Sqlite;
using Porta.Models;

namespace Porta.Services;

/// <summary>
/// Read-only search over Arca's local archive catalog. Arca owns archive parsing and indexing;
/// Porta only reads the documented SQLite search contract.
/// </summary>
public static class ArchiveCatalogSearch
{
    public const int DefaultMaxResults = 8;
    private const int CandidateLimit = 250;

    public static string DefaultCatalogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Arca", "catalog.db");

    public static async Task<IReadOnlyList<ArchiveEntry>> SearchAsync(
        string catalogPath,
        string query,
        CancellationToken cancellationToken = default)
    {
        query = query.Trim();
        if (query.Length < 2 || string.IsNullOrWhiteSpace(catalogPath) || !File.Exists(catalogPath))
            return [];

        var pattern = $"%{EscapeLike(query)}%";
        var entries = new List<ArchiveEntry>();
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Path.GetFullPath(catalogPath),
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
            DefaultTimeout = 2,
        }.ToString();

        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, archive_path, archive_name, entry_path, name, extension, format, size
            FROM documents
            WHERE name LIKE $query ESCAPE '\' COLLATE NOCASE
               OR entry_path LIKE $query ESCAPE '\' COLLATE NOCASE
               OR archive_name LIKE $query ESCAPE '\' COLLATE NOCASE
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$query", pattern);
        command.Parameters.AddWithValue("$limit", CandidateLimit);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            entries.Add(new ArchiveEntry
            {
                Id = reader.GetString(0),
                ArchivePath = reader.GetString(1),
                ArchiveName = reader.GetString(2),
                EntryPath = reader.GetString(3),
                Name = reader.GetString(4),
                Extension = reader.GetString(5),
                Format = reader.GetString(6),
                Size = reader.GetInt64(7),
            });
        }

        return entries
            .Select(entry => (Entry: entry, Score: Math.Max(
                SearchService.Score(entry.Name, query),
                Math.Max(SearchService.Score(entry.EntryPath, query), SearchService.Score(entry.ArchiveName, query)))))
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Entry.Name, StringComparer.OrdinalIgnoreCase)
            .Take(DefaultMaxResults)
            .Select(x => x.Entry)
            .ToArray();
    }

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}

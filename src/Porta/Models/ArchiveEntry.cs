namespace Porta.Models;

/// <summary>A file entry found inside an archive indexed by Arca.</summary>
public sealed class ArchiveEntry
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string ArchiveName { get; init; } = "";
    public string ArchivePath { get; init; } = "";
    public string EntryPath { get; init; } = "";
    public string Extension { get; init; } = "";
    public string Format { get; init; } = "";
    public long Size { get; init; }

    public string Subtitle => $"{ArchiveName}  ·  {EntryPath}";
    public string Initial => Name.Length == 0 ? "?" : Name[..1].ToUpperInvariant();
}

namespace Integration.Connectors.Archive;

public sealed record ArchiveEntryContent(string Name, Stream Content);

public interface IArchiveService
{
    /// <summary>Streams each entry to the callback as it's read, so <c>decompress</c> never
    /// materialises the whole archive in memory. Throws <see cref="ArchiveLimitExceededException"/>
    /// the instant any <see cref="ArchiveLimits"/> threshold is crossed.</summary>
    public Task DecompressAsync(
        Stream archive,
        ArchiveLimits limits,
        Func<ArchiveEntryContent, CancellationToken, Task> onEntry,
        CancellationToken ct);

    /// <summary>Zips the given entries with deterministic ordering and fixed entry
    /// timestamps, so the same logical input always produces a byte-identical archive.</summary>
    public Task CompressAsync(IReadOnlyList<ArchiveEntryContent> entries, Stream output, CancellationToken ct);
}

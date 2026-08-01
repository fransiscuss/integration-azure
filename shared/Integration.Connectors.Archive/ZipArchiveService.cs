using System.IO.Compression;

namespace Integration.Connectors.Archive;

public sealed class ZipArchiveService : IArchiveService
{
    private static readonly DateTimeOffset FixedEntryTimestamp = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public async Task DecompressAsync(
        Stream archive,
        ArchiveLimits limits,
        Func<ArchiveEntryContent, CancellationToken, Task> onEntry,
        CancellationToken ct)
    {
        using var zip = new ZipArchive(archive, ZipArchiveMode.Read, leaveOpen: true);

        if (zip.Entries.Count > limits.MaxEntries)
        {
            throw new ArchiveLimitExceededException(
                $"archive has {zip.Entries.Count} entries, exceeding the limit of {limits.MaxEntries}");
        }

        long totalUncompressed = 0;
        foreach (var entry in zip.Entries)
        {
            ct.ThrowIfCancellationRequested();

            if (string.IsNullOrEmpty(entry.Name))
            {
                continue; // directory entry
            }

            RejectPathTraversal(entry.FullName);

            if (entry.Length > limits.MaxUncompressedBytesPerEntry)
            {
                throw new ArchiveLimitExceededException(
                    $"entry '{entry.FullName}' is {entry.Length} bytes uncompressed, exceeding the per-entry limit");
            }

            var ratio = entry.CompressedLength == 0 ? entry.Length : (double)entry.Length / entry.CompressedLength;
            if (ratio > limits.MaxCompressionRatio)
            {
                throw new ArchiveLimitExceededException(
                    $"entry '{entry.FullName}' has a compression ratio of {ratio:F0}:1, exceeding the limit of {limits.MaxCompressionRatio:F0}:1");
            }

            totalUncompressed += entry.Length;
            if (totalUncompressed > limits.MaxTotalUncompressedBytes)
            {
                throw new ArchiveLimitExceededException(
                    $"archive exceeds the total uncompressed size limit of {limits.MaxTotalUncompressedBytes} bytes");
            }

            await using var entryStream = entry.Open();
            await onEntry(new ArchiveEntryContent(entry.FullName, entryStream), ct);
        }
    }

    public async Task CompressAsync(IReadOnlyList<ArchiveEntryContent> entries, Stream output, CancellationToken ct)
    {
        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        foreach (var item in entries.OrderBy(e => e.Name, StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            var entry = zip.CreateEntry(item.Name, CompressionLevel.SmallestSize);
            entry.LastWriteTime = FixedEntryTimestamp;
            await using var entryStream = entry.Open();
            await item.Content.CopyToAsync(entryStream, ct);
        }
    }

    private static void RejectPathTraversal(string entryFullName)
    {
        var normalized = entryFullName.Replace('\\', '/');
        if (normalized.StartsWith('/') || normalized.Contains("../", StringComparison.Ordinal))
        {
            throw new ArchiveLimitExceededException($"entry '{entryFullName}' has an unsafe path");
        }
    }
}

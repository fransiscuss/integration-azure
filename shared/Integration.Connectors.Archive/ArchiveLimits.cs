namespace Integration.Connectors.Archive;

/// <summary>Guards absent entirely from the source repo's <c>unzipper.Parse({ forceStream:
/// true })</c> call. Defaults are conservative; connectors override them from their own
/// config when a legitimate archive is expected to be larger.</summary>
public sealed record ArchiveLimits
{
    public int MaxEntries { get; init; } = 1_000;

    public long MaxUncompressedBytesPerEntry { get; init; } = 500L * 1024 * 1024;

    public long MaxTotalUncompressedBytes { get; init; } = 2L * 1024 * 1024 * 1024;

    /// <summary>Uncompressed:compressed ratio above which an entry is rejected as a
    /// suspected zip bomb.</summary>
    public double MaxCompressionRatio { get; init; } = 100;

    public static ArchiveLimits Default { get; } = new();
}

public sealed class ArchiveLimitExceededException(string reason) : Exception(reason);

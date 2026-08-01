namespace Decompress.Processing;

public enum DecompressOutcome
{
    Processed,
    DeadLetter,
}

/// <summary>The processor's verdict; the function translates it into a Service Bus
/// settlement. Transient failures never produce a result — they propagate so the function
/// can abandon the message instead.</summary>
public sealed record DecompressResult(
    DecompressOutcome Outcome,
    int EntriesExtracted,
    string? DeadLetterReason = null,
    string? DeadLetterDescription = null)
{
    public static DecompressResult Processed(int entriesExtracted) =>
        new(DecompressOutcome.Processed, entriesExtracted);

    public static DecompressResult DeadLetter(string reason, string description) =>
        new(DecompressOutcome.DeadLetter, 0, reason, description);
}

/// <summary>Stable dead-letter reasons, so DLQ alerting can group on them.</summary>
public static class DeadLetterReasons
{
    public const string MalformedEnvelope = "MalformedEnvelope";

    public const string SourceBlobNotFound = "SourceBlobNotFound";

    public const string InvalidArchive = "InvalidArchive";

    public const string ArchiveLimitExceeded = "ArchiveLimitExceeded";
}

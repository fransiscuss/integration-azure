namespace Integration.Abstractions;

/// <summary>A row in the Cosmos status ledger. <see cref="ETag"/> is round-tripped by
/// <c>IPipelineLedger.UpdateAsync</c> as an If-Match precondition — callers must re-read
/// after a concurrency conflict rather than retry blind.</summary>
public sealed record PipelineLedgerRecord
{
    public required string Id { get; init; }

    public required string PartitionKey { get; init; }

    public required string Publisher { get; init; }

    public required string InterfaceName { get; init; }

    public string? Subscriber { get; init; }

    public required string FileName { get; init; }

    public DateTimeOffset? FileTimestamp { get; init; }

    public required LedgerStatus Status { get; init; }

    public string? FailureReason { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset UpdatedAt { get; init; }

    public string? ETag { get; init; }
}

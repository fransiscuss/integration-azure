namespace Integration.Abstractions;

/// <summary>The status ledger every connector reads/writes for idempotency and sequencing.
/// Backed by Cosmos DB in <c>Integration.Core</c>; the interface lives here so connectors
/// that only need to read (e.g. <c>sequence</c>) don't pull in the Cosmos SDK transitively.</summary>
public interface IPipelineLedger
{
    public Task<PipelineLedgerRecord?> FindAsync(string id, string partitionKey, CancellationToken ct);

    /// <summary>Creates the row if it does not already exist. Returns <see langword="null"/>
    /// when a row with this id already exists — the caller decides whether that means
    /// "duplicate, consume silently" or "retry of a failed attempt, proceed".</summary>
    public Task<PipelineLedgerRecord?> TryCreateAsync(PipelineLedgerRecord record, CancellationToken ct);

    /// <summary>Optimistic-concurrency update using <see cref="PipelineLedgerRecord.ETag"/>
    /// as the If-Match precondition. Throws <see cref="LedgerConcurrencyException"/> on a
    /// conflict so the caller re-reads instead of silently overwriting a concurrent change.</summary>
    public Task<PipelineLedgerRecord> UpdateAsync(PipelineLedgerRecord record, CancellationToken ct);

    /// <summary>The oldest non-terminal record for an interface, used by <c>sequence</c> and
    /// <c>delivery</c> to decide whether a message may be released yet.</summary>
    public Task<PipelineLedgerRecord?> FindOldestPendingAsync(string interfaceName, CancellationToken ct);
}

public sealed class LedgerConcurrencyException(string id) : Exception($"ledger record '{id}' was modified concurrently");

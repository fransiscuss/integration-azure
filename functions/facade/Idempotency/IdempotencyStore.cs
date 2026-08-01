using System.Net;
using Microsoft.Azure.Cosmos;

namespace Facade.Idempotency;

/// <summary>Deduplicates by the caller-supplied <c>Idempotency-Key</c> header. Distinct from
/// the pipeline ledger (<c>IPipelineLedger</c>), which is keyed by publisher/interface/file —
/// this one is keyed by whatever the caller sends and expires via Cosmos TTL rather than
/// living for the lifetime of a file's processing.</summary>
public sealed class IdempotencyStore(Container container)
{
    /// <summary>Returns <see langword="true"/> and records the key if this is the first time
    /// it's been seen; returns <see langword="false"/> if it's a replay.</summary>
    public async Task<bool> TryRecordAsync(string routeId, string idempotencyKey, TimeSpan ttl, CancellationToken ct)
    {
        var id = $"{routeId}:{idempotencyKey}";
        try
        {
            await container.CreateItemAsync(
                new IdempotencyRecord(id, routeId, (int)ttl.TotalSeconds),
                new PartitionKey(id),
                cancellationToken: ct);
            return true;
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.Conflict)
        {
            return false;
        }
    }

    private sealed record IdempotencyRecord(string id, string routeId, int ttl);
}

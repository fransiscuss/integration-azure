using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Specialized;

namespace Integration.Core.Concurrency;

/// <summary>Distributed lock backed by a blob lease, for singleton work that must not run
/// concurrently across scaled-out instances — the source repo's <c>publish</c> timer trigger
/// has no such guard, so a scale-out poll can download and archive the same remote file
/// twice. Acquire once per timer tick; release (or let the lease expire) when done.</summary>
public sealed class BlobLeaseLock
{
    private readonly BlobClient _marker;

    public BlobLeaseLock(BlobContainerClient container, string markerBlobName)
    {
        _marker = container.GetBlobClient(markerBlobName);
    }

    /// <summary>Attempts to acquire the lock. Returns <see langword="null"/> if another
    /// instance already holds it — the caller should simply skip this run, not retry
    /// in-process, since the other instance is doing the work.</summary>
    public async Task<IAsyncDisposable?> TryAcquireAsync(TimeSpan duration, CancellationToken ct)
    {
        if (!await _marker.ExistsAsync(ct))
        {
            await _marker.UploadAsync(BinaryData.FromString(string.Empty), overwrite: false, ct);
        }

        var leaseClient = _marker.GetBlobLeaseClient();
        try
        {
            await leaseClient.AcquireAsync(duration, cancellationToken: ct);
            return new LeaseHandle(leaseClient);
        }
        catch (RequestFailedException ex) when (ex.Status == 409)
        {
            return null;
        }
    }

    private sealed class LeaseHandle(BlobLeaseClient client) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                await client.ReleaseAsync();
            }
            catch (RequestFailedException)
            {
                // lease already expired — nothing to release
            }
        }
    }
}

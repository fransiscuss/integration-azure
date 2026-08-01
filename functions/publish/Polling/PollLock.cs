using Integration.Core.Concurrency;

namespace Publish.Polling;

/// <summary>Seam over <see cref="BlobLeaseLock"/> (which is sealed) so the trigger's
/// skip-when-locked behaviour is unit-testable. <see langword="null"/> means another
/// instance holds the lock.</summary>
public interface IPollLock
{
    public Task<IAsyncDisposable?> TryAcquireAsync(CancellationToken ct);
}

public sealed class BlobLeasePollLock(BlobLeaseLock inner, TimeSpan duration) : IPollLock
{
    public Task<IAsyncDisposable?> TryAcquireAsync(CancellationToken ct) =>
        inner.TryAcquireAsync(duration, ct);
}

using Azure.Storage.Blobs;

namespace Integration.Core.Health;

public sealed class BlobStorageHealthProbe(BlobContainerClient client) : IHealthProbe
{
    public string Name => "storage";

    public async Task<HealthProbeResult> CheckAsync(CancellationToken ct)
    {
        var exists = await client.ExistsAsync(ct);
        return exists.Value
            ? HealthProbeResult.Ok()
            : HealthProbeResult.Unhealthy($"container '{client.Name}' not found");
    }
}

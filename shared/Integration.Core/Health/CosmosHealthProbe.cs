using Microsoft.Azure.Cosmos;

namespace Integration.Core.Health;

public sealed class CosmosHealthProbe(Container container) : IHealthProbe
{
    public string Name => "cosmos";

    public async Task<HealthProbeResult> CheckAsync(CancellationToken ct)
    {
        try
        {
            await container.ReadContainerAsync(cancellationToken: ct);
            return HealthProbeResult.Ok();
        }
        catch (CosmosException ex)
        {
            return HealthProbeResult.Unhealthy(ex.Message);
        }
    }
}

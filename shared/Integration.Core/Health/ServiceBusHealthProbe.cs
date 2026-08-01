using Azure.Messaging.ServiceBus.Administration;

namespace Integration.Core.Health;

public sealed class ServiceBusHealthProbe(ServiceBusAdministrationClient client, string queueName) : IHealthProbe
{
    public string Name => "servicebus";

    public async Task<HealthProbeResult> CheckAsync(CancellationToken ct)
    {
        var exists = await client.QueueExistsAsync(queueName, ct);
        return exists.Value
            ? HealthProbeResult.Ok()
            : HealthProbeResult.Unhealthy($"queue '{queueName}' not found");
    }
}

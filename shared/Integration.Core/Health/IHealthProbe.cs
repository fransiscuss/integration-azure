namespace Integration.Core.Health;

/// <summary>A single dependency check contributing to a connector's <c>/health/ready</c>
/// response. Registered per connector for whatever it actually depends on — a queue-triggered
/// connector typically registers Service Bus + one more; <c>publish</c> also registers SFTP.</summary>
public interface IHealthProbe
{
    public string Name { get; }

    public Task<HealthProbeResult> CheckAsync(CancellationToken ct);
}

public sealed record HealthProbeResult(bool Healthy, string? Detail = null)
{
    public static HealthProbeResult Ok() => new(true);

    public static HealthProbeResult Unhealthy(string detail) => new(false, detail);
}

namespace Integration.Core.Health;

public sealed record HealthReport(bool Healthy, IReadOnlyDictionary<string, HealthProbeResult> Probes)
{
    public static async Task<HealthReport> RunAsync(IEnumerable<IHealthProbe> probes, CancellationToken ct)
    {
        var results = new Dictionary<string, HealthProbeResult>();
        foreach (var probe in probes)
        {
            try
            {
                results[probe.Name] = await probe.CheckAsync(ct);
            }
            catch (Exception ex)
            {
                results[probe.Name] = HealthProbeResult.Unhealthy(ex.Message);
            }
        }

        return new HealthReport(results.Values.All(r => r.Healthy), results);
    }
}

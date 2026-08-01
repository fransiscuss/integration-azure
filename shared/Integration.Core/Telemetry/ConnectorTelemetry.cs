using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Integration.Core.Telemetry;

/// <summary>One <see cref="ActivitySource"/> and <see cref="Meter"/> per connector,
/// registered as a singleton in each connector's <c>Program.cs</c>. Spans use the W3C trace
/// context that the Azure SDKs propagate automatically; business keys (publisher, interface,
/// file name) are attached as span attributes and log scopes rather than smuggled into the
/// trace id itself, which is what the source repo's <c>"${publisher}-${interface}-${file}"</c>
/// traceId does.</summary>
public sealed class ConnectorTelemetry
{
    public ConnectorTelemetry(string connectorName)
    {
        ConnectorName = connectorName;
        ActivitySource = new ActivitySource($"IntegrationAzure.{connectorName}");
        Meter = new Meter($"IntegrationAzure.{connectorName}");
        MessagesProcessed = Meter.CreateCounter<long>("messages.processed", description: "Messages successfully processed");
        MessagesDeadLettered = Meter.CreateCounter<long>("messages.dead_lettered", description: "Messages sent to the dead-letter queue");
        MessagesRequeued = Meter.CreateCounter<long>("messages.requeued", description: "Messages abandoned or scheduled for retry");
        ProcessingDuration = Meter.CreateHistogram<double>("messages.processing_duration_ms", unit: "ms");
    }

    public string ConnectorName { get; }

    public ActivitySource ActivitySource { get; }

    public Meter Meter { get; }

    public Counter<long> MessagesProcessed { get; }

    public Counter<long> MessagesDeadLettered { get; }

    public Counter<long> MessagesRequeued { get; }

    public Histogram<double> ProcessingDuration { get; }

    /// <summary>Starts a span tagged with the business correlation key so App Insights
    /// searches by publisher/interface/file still work, on top of a real distributed trace.</summary>
    public Activity? StartActivity(string name, string publisher, string interfaceName, string? fileName = null)
    {
        var activity = ActivitySource.StartActivity(name);
        activity?.SetTag("integration.publisher", publisher);
        activity?.SetTag("integration.interface", interfaceName);
        if (fileName is not null)
        {
            activity?.SetTag("integration.file_name", fileName);
        }

        return activity;
    }
}

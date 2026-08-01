namespace Integration.Abstractions;

/// <summary>The message every processing connector passes to the next one on a Service Bus
/// queue. Carries a *reference* to the resolved connector-instance config (blob URI + ETag)
/// rather than the source repo's pattern of deep-merging the whole config object into the
/// message body — the config for an interface can then change without re-shaping every
/// message already in flight.</summary>
public sealed record PipelineEnvelope
{
    /// <summary>Stable identifier for this file/event across the whole pipeline. Used as the
    /// Service Bus <c>MessageId</c> for native duplicate detection and as the ledger id seed.</summary>
    public required string EventId { get; init; }

    public required string Publisher { get; init; }

    public required string InterfaceName { get; init; }

    public string? Subscriber { get; init; }

    /// <summary>Named regex-group captures from the originating filename (e.g. a <c>ts</c>
    /// group), available to downstream filename and expression templates as <c>{ts}</c>.</summary>
    public IReadOnlyDictionary<string, string> FileNameTokens { get; init; } =
        new Dictionary<string, string>();

    public required BlobLocation Source { get; init; }

    public BlobLocation? Output { get; init; }

    /// <summary>Reference to the connector-instance config this envelope was created under.
    /// A connector resolves this once per invocation via the blob-backed configuration
    /// provider rather than trusting a copy embedded in the message.</summary>
    public string? ConfigBlobUri { get; init; }

    public string? ConfigETag { get; init; }

    /// <summary>Business correlation key kept for log/metric searchability
    /// (<c>publisher/interface/fileName</c>), distinct from the W3C trace context that
    /// Azure.Messaging.ServiceBus already propagates automatically.</summary>
    public string? CorrelationId { get; init; }

    public PipelineEnvelope WithOutput(BlobLocation output) => this with { Output = output };
}

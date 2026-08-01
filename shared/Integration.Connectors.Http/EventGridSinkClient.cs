using Azure.Messaging;
using Azure.Messaging.EventGrid;
using Polly;

namespace Integration.Connectors.Http;

/// <summary>Thin, resilience-wrapped publisher used by the <c>facade</c> and <c>sender</c>
/// connectors. Takes an already-mapped <see cref="CloudEvent"/> — the facade's expression
/// evaluator builds it; this type only knows how to send it.</summary>
public sealed class EventGridSinkClient(EventGridPublisherClient client, ResiliencePipeline resilience)
{
    public Task PublishAsync(CloudEvent cloudEvent, CancellationToken ct) =>
        resilience.ExecuteAsync(async token => await client.SendEventAsync(cloudEvent, token), ct).AsTask();
}

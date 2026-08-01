using Integration.Abstractions;

namespace Subscription.Messaging;

/// <summary>Sends the routed envelope to a downstream queue. Abstracted so the routing
/// decision logic can be unit-tested without a Service Bus connection.</summary>
public interface IEnvelopeDispatcher
{
    public Task DispatchAsync(string queueName, PipelineEnvelope envelope, CancellationToken ct);
}

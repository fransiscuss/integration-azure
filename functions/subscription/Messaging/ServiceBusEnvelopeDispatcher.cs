using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using Azure.Messaging.ServiceBus;
using Integration.Abstractions;

namespace Subscription.Messaging;

/// <summary>Service Bus-backed dispatcher. Senders are cached per resolved queue name —
/// creating one per message would open a new AMQP link per dispatch. <c>MessageId</c> is
/// the envelope's <c>EventId</c> so native duplicate detection absorbs redeliveries.</summary>
public sealed class ServiceBusEnvelopeDispatcher(ServiceBusClient client) : IEnvelopeDispatcher
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly ConcurrentDictionary<string, ServiceBusSender> _senders = new(StringComparer.Ordinal);

    public async Task DispatchAsync(string queueName, PipelineEnvelope envelope, CancellationToken ct)
    {
        var sender = _senders.GetOrAdd(queueName, client.CreateSender);
        var message = new ServiceBusMessage(JsonSerializer.SerializeToUtf8Bytes(envelope, JsonOptions))
        {
            MessageId = envelope.EventId,
            ContentType = "application/json",
            CorrelationId = envelope.CorrelationId ?? envelope.EventId,
        };
        await sender.SendMessageAsync(message, ct);
    }
}

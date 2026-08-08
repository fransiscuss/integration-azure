using Azure.Messaging.ServiceBus;
using Integration.Abstractions;

namespace Integration.Core.Messaging;

/// <summary>Non-blocking requeue used by <c>delivery</c> and <c>sequence</c>: a delayed copy
/// of the envelope is scheduled on the queue and the current message completes, so waiting
/// never holds the Service Bus lock (the source repo slept in-process instead). The
/// <c>MessageId</c> gets a per-attempt suffix because the bare EventId would collide with
/// the just-completed original inside the queue's duplicate-detection window.</summary>
public static class ScheduledRequeue
{
    public static async Task ScheduleAsync(
        ServiceBusClient client,
        string queueName,
        PipelineEnvelope envelope,
        int deliveryCount,
        TimeSpan delay,
        CancellationToken ct)
    {
        await using var sender = client.CreateSender(queueName);
        var copy = new ServiceBusMessage(BinaryData.FromObjectAsJson(envelope))
        {
            MessageId = $"{envelope.EventId}:r{deliveryCount}",
            CorrelationId = envelope.CorrelationId,
            ContentType = "application/json",
        };
        await sender.ScheduleMessageAsync(copy, DateTimeOffset.UtcNow.Add(delay), ct);
    }
}

using Azure.Messaging.ServiceBus;
using Microsoft.Azure.Functions.Worker;

namespace Integration.Core.Messaging;

/// <summary>Native dead-lettering. Replaces the source repo's <c>x-dlq</c> workaround —
/// re-sending a poison message to its own input queue with <c>timeToLive: 1</c> so it
/// expires into the real DLQ — with a direct call to the broker's dead-letter sub-queue.</summary>
public static class DeadLetterHelper
{
    public static Task DeadLetterAsync(
        ServiceBusMessageActions actions,
        ServiceBusReceivedMessage message,
        string reason,
        string? description = null,
        CancellationToken ct = default) =>
        actions.DeadLetterMessageAsync(
            message,
            deadLetterReason: reason,
            deadLetterErrorDescription: description,
            cancellationToken: ct);
}

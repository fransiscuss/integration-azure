using Azure;
using Azure.Messaging.ServiceBus;

namespace WebhookDelivery.Delivery;

/// <summary>Failures worth abandoning the message for — the host redelivers up to the
/// queue's maxDeliveryCount. Everything else is treated as permanent for this message.</summary>
public static class TransientClassifier
{
    public static bool IsTransient(Exception ex) => ex switch
    {
        RequestFailedException rfe => rfe.Status is 408 or 429 or >= 500,
        ServiceBusException sbe => sbe.IsTransient,
        HttpRequestException => true,
        IOException => true,
        TimeoutException => true,
        TaskCanceledException => true,
        _ => false,
    };
}

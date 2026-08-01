using Azure;
using Azure.Messaging.ServiceBus;

namespace Decompress.Processing;

/// <summary>Failures worth abandoning the message for — the host will redeliver up to the
/// queue's maxDeliveryCount. Anything else propagates as an unhandled exception, which the
/// host also abandons, so the distinction exists only for telemetry and log clarity.</summary>
public static class TransientErrors
{
    public static bool IsTransient(Exception ex) => ex switch
    {
        RequestFailedException rfe => rfe.Status is 408 or 429 or >= 500,
        ServiceBusException sbe => sbe.IsTransient,
        IOException => true,
        TimeoutException => true,
        TaskCanceledException => true,
        _ => false,
    };
}

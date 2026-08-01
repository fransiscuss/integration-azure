using System.Net;
using Azure;
using Azure.Messaging.ServiceBus;
using Microsoft.Azure.Cosmos;

namespace Subscription.Messaging;

/// <summary>Decides abandon-vs-dead-letter. Transient dependency failures are abandoned so
/// the host retries up to <c>maxDeliveryCount</c>; anything not recognised here propagates
/// as a function error, which the host also treats as a retry — only config- or
/// payload-determined failures are dead-lettered explicitly.</summary>
internal static class TransientErrors
{
    public static bool IsTransient(Exception ex) => ex switch
    {
        ServiceBusException sb => sb.IsTransient,
        CosmosException cosmos => IsTransientStatus((int)cosmos.StatusCode),
        RequestFailedException request => IsTransientStatus(request.Status),
        HttpRequestException => true,
        IOException => true,
        TimeoutException => true,
        OperationCanceledException => true,
        _ => false,
    };

    private static bool IsTransientStatus(int status) => status is
        (int)HttpStatusCode.RequestTimeout
        or (int)HttpStatusCode.TooManyRequests
        or (int)HttpStatusCode.InternalServerError
        or (int)HttpStatusCode.BadGateway
        or (int)HttpStatusCode.ServiceUnavailable
        or (int)HttpStatusCode.GatewayTimeout;
}

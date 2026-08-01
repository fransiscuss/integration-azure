using Azure;
using Azure.Messaging.ServiceBus;
using Microsoft.Azure.Cosmos;

namespace Postprocessing.Processing;

/// <summary>Decides whether a failure is worth a broker redelivery (abandon) or is
/// deterministic for this message (dead-letter). Mirrors the predicate baked into
/// <c>Integration.Core.Resilience.ResiliencePipelines</c>, extended with the Azure SDK
/// exception types this connector actually calls — the Polly pipelines deliberately don't
/// know about Service Bus settlement, so the classification lives next to the settle
/// decision that uses it.</summary>
public static class TransientClassifier
{
    public static bool IsTransient(Exception ex) => ex switch
    {
        TimeoutException => true,
        TaskCanceledException => true,
        IOException => true,
        RequestFailedException rfe => IsTransientStatus(rfe.Status),
        CosmosException cosmos => IsTransientStatus((int)cosmos.StatusCode),
        ServiceBusException sbe => sbe.IsTransient,
        _ => false,
    };

    // 449 is Cosmos' "retry with" — the request is safe to replay
    private static bool IsTransientStatus(int status) =>
        status is 408 or 429 or 449 or >= 500;
}

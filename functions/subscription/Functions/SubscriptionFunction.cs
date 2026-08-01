using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Integration.Abstractions;
using Integration.Core.Messaging;
using Integration.Core.Telemetry;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using Subscription.Messaging;
using Subscription.Routing;

namespace Subscription.Functions;

public sealed class SubscriptionFunction(
    SubscriptionRouter router,
    ConnectorTelemetry telemetry,
    ILogger<SubscriptionFunction> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    [Function("SubscriptionRouter")]
    public async Task Run(
        [ServiceBusTrigger("%INPUT_QUEUE_NAME%", Connection = "SERVICE_BUS_NAMESPACE")] ServiceBusReceivedMessage message,
        ServiceBusMessageActions actions,
        CancellationToken ct)
    {
        var envelope = Deserialize(message);
        if (envelope is null)
        {
            await DeadLetterHelper.DeadLetterAsync(
                actions, message, DeadLetterReasons.InvalidEnvelope, "message body is not a valid PipelineEnvelope", ct);
            telemetry.MessagesDeadLettered.Add(1);
            return;
        }

        try
        {
            switch (await router.RouteAsync(envelope, ct))
            {
                case RoutingOutcome.Dispatched dispatched:
                    telemetry.MessagesProcessed.Add(1);
                    if (logger.IsEnabled(LogLevel.Information))
                    {
                        logger.LogInformation(
                            "Routed event {EventId} ({Publisher}/{Interface}/{File}) to queue {Queue}",
                            envelope.EventId, envelope.Publisher, envelope.InterfaceName, envelope.Source.Path, dispatched.QueueName);
                    }

                    break;

                case RoutingOutcome.Rejected rejected:
                    await DeadLetterHelper.DeadLetterAsync(actions, message, rejected.Reason, rejected.Description, ct);
                    telemetry.MessagesDeadLettered.Add(1);
                    break;
            }
        }
        catch (Exception ex) when (TransientErrors.IsTransient(ex) && !ct.IsCancellationRequested)
        {
            telemetry.MessagesRequeued.Add(1);
            logger.LogWarning(ex, "Transient failure routing event {EventId}; abandoning for retry", envelope.EventId);
            await actions.AbandonMessageAsync(message, cancellationToken: ct);
        }
    }

    private static PipelineEnvelope? Deserialize(ServiceBusReceivedMessage message)
    {
        try
        {
            return message.Body.ToObjectFromJson<PipelineEnvelope>(JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

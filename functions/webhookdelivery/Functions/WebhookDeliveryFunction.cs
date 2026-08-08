using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Integration.Abstractions;
using Integration.Core.Messaging;
using Integration.Core.Telemetry;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using WebhookDelivery.Delivery;

namespace WebhookDelivery.Functions;

/// <summary>Queue trigger carrying one <see cref="PipelineEnvelope"/> per message. Decisions
/// live in <see cref="WebhookDeliveryProcessor"/>; this class owns settlement —
/// <c>AutoCompleteMessages = false</c> so every branch settles explicitly.</summary>
public sealed class WebhookDeliveryFunction(
    WebhookDeliveryProcessor processor,
    ConnectorTelemetry telemetry,
    ILogger<WebhookDeliveryFunction> logger)
{
    [Function("WebhookDelivery")]
    public async Task Run(
        [ServiceBusTrigger("%INPUT_QUEUE%", Connection = "SERVICE_BUS_NAMESPACE", AutoCompleteMessages = false)] ServiceBusReceivedMessage message,
        ServiceBusMessageActions actions,
        CancellationToken ct)
    {
        PipelineEnvelope? envelope;
        try
        {
            envelope = message.Body.ToObjectFromJson<PipelineEnvelope>();
        }
        catch (JsonException ex)
        {
            await DeadLetter(actions, message, "InvalidEnvelope", ex.Message, ct);
            return;
        }

        if (envelope is null)
        {
            await DeadLetter(actions, message, "InvalidEnvelope", "message body deserialized to null", ct);
            return;
        }

        var source = envelope.Output ?? envelope.Source;
        using var activity = telemetry.StartActivity(
            "webhookdelivery.process", envelope.Publisher, envelope.InterfaceName, source.Path.Split('/')[^1]);

        var result = await processor.ProcessAsync(envelope, ct);
        switch (result.Decision)
        {
            case WebhookDecision.Completed:
                await actions.CompleteMessageAsync(message, ct);
                telemetry.MessagesProcessed.Add(1);
                break;
            case WebhookDecision.DuplicateSkipped:
                await actions.CompleteMessageAsync(message, ct);
                if (logger.IsEnabled(LogLevel.Information))
                {
                    logger.LogInformation("event {EventId} already marked Delivered; skipping", envelope.EventId);
                }

                break;
            case WebhookDecision.Abandon:
                await actions.AbandonMessageAsync(message, cancellationToken: ct);
                telemetry.MessagesRequeued.Add(1);
                break;
            case WebhookDecision.DeadLetter:
                await DeadLetter(actions, message, result.DeadLetterReason!, result.DeadLetterDescription, ct);
                break;
        }
    }

    private async Task DeadLetter(
        ServiceBusMessageActions actions, ServiceBusReceivedMessage message,
        string reason, string? description, CancellationToken ct)
    {
        logger.LogWarning("dead-lettering message as {Reason}: {Description}", reason, description);
        telemetry.MessagesDeadLettered.Add(1);
        await DeadLetterHelper.DeadLetterAsync(actions, message, reason, description, ct);
    }
}

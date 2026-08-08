using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Delivery.Sequenced;
using Integration.Abstractions;
using Integration.Core.Messaging;
using Integration.Core.Telemetry;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Delivery.Functions;

/// <summary>Queue trigger carrying one <see cref="PipelineEnvelope"/> per message. Decisions
/// live in <see cref="DeliveryProcessor"/>; this class owns settlement and the scheduled
/// requeue — the current message always settles, its delayed copy carries the retry.</summary>
public sealed class DeliveryFunction(
    DeliveryProcessor processor,
    ServiceBusClient serviceBus,
    IConfiguration configuration,
    ConnectorTelemetry telemetry,
    ILogger<DeliveryFunction> logger)
{
    [Function("Delivery")]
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
            "delivery.process", envelope.Publisher, envelope.InterfaceName, source.Path.Split('/')[^1]);

        var result = await processor.ProcessAsync(
            envelope,
            (env, delay, requeueCt) => ScheduleRequeueAsync(env, message, delay, requeueCt),
            ct);

        switch (result.Decision)
        {
            case DeliveryDecision.Completed:
                await actions.CompleteMessageAsync(message, ct);
                telemetry.MessagesProcessed.Add(1);
                break;
            case DeliveryDecision.Requeued:
                // the scheduled copy is the retry; completing the current message is what
                // makes the wait non-blocking
                await actions.CompleteMessageAsync(message, ct);
                telemetry.MessagesRequeued.Add(1);
                break;
            case DeliveryDecision.DuplicateSkipped:
                await actions.CompleteMessageAsync(message, ct);
                if (logger.IsEnabled(LogLevel.Information))
                {
                    logger.LogInformation("event {EventId} already marked Delivered; skipping re-upload", envelope.EventId);
                }

                break;
            case DeliveryDecision.Abandon:
                await actions.AbandonMessageAsync(message, cancellationToken: ct);
                telemetry.MessagesRequeued.Add(1);
                break;
            case DeliveryDecision.DeadLetter:
                await DeadLetter(actions, message, result.DeadLetterReason!, result.DeadLetterDescription, ct);
                break;
        }
    }

    private async Task ScheduleRequeueAsync(
        PipelineEnvelope envelope, ServiceBusReceivedMessage current, TimeSpan delay, CancellationToken ct)
    {
        var inputQueue = configuration["INPUT_QUEUE"]
            ?? throw new InvalidOperationException("INPUT_QUEUE is required");
        await using var sender = serviceBus.CreateSender(inputQueue);
        // the EventId alone would collide with the just-completed message inside the
        // duplicate-detection window, so each attempt gets its own suffix
        var copy = new ServiceBusMessage(BinaryData.FromObjectAsJson(envelope))
        {
            MessageId = $"{envelope.EventId}:r{current.DeliveryCount}",
            CorrelationId = envelope.CorrelationId,
            ContentType = "application/json",
        };
        await sender.ScheduleMessageAsync(copy, DateTimeOffset.UtcNow.Add(delay), ct);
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

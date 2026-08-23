using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Integration.Abstractions;
using Integration.Core.Messaging;
using Integration.Core.Telemetry;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sequence.Gate;
using Sequence.Options;

namespace Sequence.Functions;

/// <summary>Queue trigger behind the ordering gate. The gate's verdict maps to settlement:
/// release forwards the envelope downstream and completes; hold schedules a delayed copy on
/// the input queue and completes; transient ledger failures abandon for host redelivery.</summary>
public sealed class SequenceFunction(
    SequenceGate gate,
    IOptions<SequenceOptions> options,
    ServiceBusClient serviceBus,
    IConfiguration configuration,
    ConnectorTelemetry telemetry,
    ILogger<SequenceFunction> logger)
{
    [Function("Sequence")]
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
            "sequence.gate", envelope.Publisher, envelope.InterfaceName, source.Path.Split('/')[^1]);

        var result = await gate.EvaluateAsync(envelope, ct);
        switch (result.Decision)
        {
            case GateDecision.Release:
                {
                    var sender = serviceBus.CreateSender(options.Value.OutputQueue);
                    await sender.SendMessageAsync(new ServiceBusMessage(BinaryData.FromObjectAsJson(envelope))
                    {
                        MessageId = envelope.EventId,
                        CorrelationId = envelope.CorrelationId,
                        ContentType = "application/json",
                    }, ct);
                    await actions.CompleteMessageAsync(message, ct);
                    telemetry.MessagesProcessed.Add(1);
                    break;
                }
            case GateDecision.Hold:
                {
                    var inputQueue = configuration["INPUT_QUEUE"]
                        ?? throw new InvalidOperationException("INPUT_QUEUE is required");
                    await ScheduledRequeue.ScheduleAsync(
                        serviceBus, inputQueue, envelope, message.DeliveryCount, options.Value.RetryDelay, ct);
                    await actions.CompleteMessageAsync(message, ct);
                    telemetry.MessagesRequeued.Add(1);
                    break;
                }
            case GateDecision.Abandon:
                await actions.AbandonMessageAsync(message, cancellationToken: ct);
                telemetry.MessagesRequeued.Add(1);
                break;
            case GateDecision.DeadLetter:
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

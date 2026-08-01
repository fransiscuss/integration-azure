using System.Diagnostics;
using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Decompress.Processing;
using Integration.Abstractions;
using Integration.Core.Messaging;
using Integration.Core.Telemetry;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace Decompress.Functions;

/// <summary>Queue trigger behind the whole connector: every invocation resolves to
/// extract-and-fan-out driven by config, never per-integration code. Settlement is decided
/// here — dead-letter for poison, abandon for transient, complete (implicit) on success.</summary>
public sealed class DecompressFunction(
    DecompressProcessor processor,
    ServiceBusSender outputSender,
    ConnectorTelemetry telemetry,
    ILogger<DecompressFunction> logger)
{
    [Function("Decompress")]
    public async Task Run(
        [ServiceBusTrigger("%INPUT_QUEUE%", Connection = "SERVICE_BUS_NAMESPACE")] ServiceBusReceivedMessage message,
        ServiceBusMessageActions messageActions,
        CancellationToken ct)
    {
        var envelope = Deserialize(message);
        if (envelope is null)
        {
            await DeadLetterHelper.DeadLetterAsync(
                messageActions, message, DeadLetterReasons.MalformedEnvelope, "body is not a valid PipelineEnvelope", ct);
            telemetry.MessagesDeadLettered.Add(1);
            return;
        }

        using var activity = telemetry.StartActivity(
            "decompress.process", envelope.Publisher, envelope.InterfaceName, Path.GetFileName(envelope.Source.Path));
        var start = Stopwatch.GetTimestamp();

        try
        {
            var result = await processor.ProcessAsync(envelope, PublishEntryAsync, ct);
            if (result.Outcome == DecompressOutcome.DeadLetter)
            {
                await DeadLetterHelper.DeadLetterAsync(messageActions, message, result.DeadLetterReason!, result.DeadLetterDescription, ct);
                telemetry.MessagesDeadLettered.Add(1);
                activity?.SetTag("decompress.dead_letter_reason", result.DeadLetterReason);
                return;
            }

            telemetry.MessagesProcessed.Add(1);
            activity?.SetTag("decompress.entries_extracted", result.EntriesExtracted);
        }
        catch (Exception ex) when (TransientErrors.IsTransient(ex))
        {
            // Let the host redeliver up to maxDeliveryCount instead of dead-lettering a
            // throttled or briefly unreachable dependency.
            await messageActions.AbandonMessageAsync(message, cancellationToken: ct);
            telemetry.MessagesRequeued.Add(1);
            logger.LogWarning(ex, "transient failure processing {EventId}, message abandoned", envelope.EventId);
        }
        finally
        {
            telemetry.ProcessingDuration.Record(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }
    }

    private static PipelineEnvelope? Deserialize(ServiceBusReceivedMessage message)
    {
        try
        {
            var envelope = message.Body.ToObjectFromJson<PipelineEnvelope>();
            return envelope?.Source is null || string.IsNullOrEmpty(envelope.EventId) ? null : envelope;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private Task PublishEntryAsync(PipelineEnvelope entry, CancellationToken ct) =>
        outputSender.SendMessageAsync(new ServiceBusMessage(BinaryData.FromObjectAsJson(entry))
        {
            MessageId = entry.EventId,
            CorrelationId = entry.CorrelationId,
            Subject = entry.InterfaceName,
        }, ct);
}

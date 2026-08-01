using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Integration.Abstractions;
using Integration.Core.Messaging;
using Integration.Core.Telemetry;
using Microsoft.Azure.Functions.Worker;
using Postprocessing.Processing;

namespace Postprocessing.Functions;

/// <summary>Queue trigger carrying one <see cref="PipelineEnvelope"/> per message. All
/// decisions are made by <see cref="PostprocessingProcessor"/>; this class only owns
/// Service Bus settlement: complete on success, abandon on transient, dead-letter on
/// poison — <c>AutoCompleteMessages = false</c> so settlement is explicit in every branch.</summary>
public sealed class PostprocessingFunction(PostprocessingProcessor processor, ConnectorTelemetry telemetry)
{
    private static readonly JsonSerializerOptions EnvelopeJson = new(JsonSerializerDefaults.Web);

    [Function("Postprocessing")]
    public async Task Run(
        [ServiceBusTrigger("%Postprocessing:InputQueue%", Connection = "SERVICE_BUS_NAMESPACE", AutoCompleteMessages = false)]
        ServiceBusReceivedMessage message,
        ServiceBusMessageActions messageActions,
        CancellationToken ct)
    {
        PipelineEnvelope? envelope;
        try
        {
            envelope = message.Body.ToObjectFromJson<PipelineEnvelope>(EnvelopeJson);
        }
        catch (JsonException ex)
        {
            await DeadLetter(messageActions, message, "InvalidEnvelope", ex.Message, ct);
            return;
        }

        if (envelope is null)
        {
            await DeadLetter(messageActions, message, "InvalidEnvelope", "message body deserialized to null", ct);
            return;
        }

        using var activity = telemetry.StartActivity(
            "postprocessing.process", envelope.Publisher, envelope.InterfaceName, FileName(envelope.Source.Path));

        var result = await processor.ProcessAsync(envelope, ct);
        switch (result.Decision)
        {
            case PostprocessingDecision.Completed:
                await messageActions.CompleteMessageAsync(message, ct);
                telemetry.MessagesProcessed.Add(1);
                break;
            case PostprocessingDecision.Abandon:
                await messageActions.AbandonMessageAsync(message, cancellationToken: ct);
                telemetry.MessagesRequeued.Add(1);
                break;
            case PostprocessingDecision.DeadLetter:
                await DeadLetter(messageActions, message, result.DeadLetterReason!, result.DeadLetterDescription, ct);
                break;
        }
    }

    private async Task DeadLetter(
        ServiceBusMessageActions actions, ServiceBusReceivedMessage message,
        string reason, string? description, CancellationToken ct)
    {
        await DeadLetterHelper.DeadLetterAsync(actions, message, reason, description, ct);
        telemetry.MessagesDeadLettered.Add(1);
    }

    private static string FileName(string path) => path[(path.LastIndexOf('/') + 1)..];
}

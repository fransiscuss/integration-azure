using System.Text.Json;
using System.Xml;
using System.Xml.Xsl;
using Azure;
using Azure.Messaging.ServiceBus;
using Integration.Abstractions;
using Integration.Core.Expressions;
using Integration.Core.Messaging;
using Integration.Core.Telemetry;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using Transformation.Config;
using Transformation.Processing;

namespace Transformation.Functions;

/// <summary>Queue trigger carrying a <see cref="PipelineEnvelope"/> through one configured
/// transform. Transient dependency failures are abandoned for host redelivery (bounded by
/// the queue's <c>maxDeliveryCount</c>); anything the message can never recover from —
/// corrupt envelope, unusable instance config, unknown transformer, missing input,
/// transform failure — is dead-lettered with a specific reason. Unknown exceptions
/// propagate so the host retries them.</summary>
public sealed class TransformationFunction(
    TransformationProcessor processor,
    ConnectorTelemetry telemetry,
    ILogger<TransformationFunction> logger)
{
    private static readonly JsonSerializerOptions EnvelopeJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    [Function("Transformation")]
    public async Task Run(
        [ServiceBusTrigger("%Transformation:InputQueue%", Connection = "SERVICE_BUS_NAMESPACE", AutoCompleteMessages = false)]
        ServiceBusReceivedMessage message,
        ServiceBusMessageActions messageActions,
        CancellationToken ct)
    {
        PipelineEnvelope? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<PipelineEnvelope>(message.Body.ToString(), EnvelopeJsonOptions);
        }
        catch (JsonException ex)
        {
            await DeadLetter(message, messageActions, "InvalidEnvelope", ex.Message, ct);
            return;
        }

        if (envelope is null)
        {
            await DeadLetter(message, messageActions, "InvalidEnvelope", "message body deserialized to null", ct);
            return;
        }

        using var activity = telemetry.StartActivity(
            "transformation.process",
            envelope.Publisher,
            envelope.InterfaceName,
            EnvelopeMetadata.FileNameOf(envelope.Source.Path));

        try
        {
            await processor.ProcessAsync(envelope, ct);
        }
        catch (InstanceConfigException ex)
        {
            await DeadLetter(message, messageActions, "InvalidConfiguration", ex.Message, ct);
            return;
        }
        catch (KeyNotFoundException ex)
        {
            await DeadLetter(message, messageActions, "UnknownTransformer", ex.Message, ct);
            return;
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
            await DeadLetter(message, messageActions, "InputNotFound", ex.Message, ct);
            return;
        }
        catch (Exception ex) when (IsTransient(ex))
        {
            logger.LogWarning(ex, "transient failure processing {EventId}; abandoning for redelivery", envelope.EventId);
            telemetry.MessagesRequeued.Add(1);
            await messageActions.AbandonMessageAsync(message, cancellationToken: ct);
            return;
        }
        catch (Exception ex) when (IsTransformFailure(ex))
        {
            await DeadLetter(message, messageActions, "TransformFailed", ex.Message, ct);
            return;
        }

        telemetry.MessagesProcessed.Add(1);
        await messageActions.CompleteMessageAsync(message, cancellationToken: ct);
    }

    private async Task DeadLetter(
        ServiceBusReceivedMessage message,
        ServiceBusMessageActions messageActions,
        string reason,
        string description,
        CancellationToken ct)
    {
        logger.LogError("dead-lettering message as {Reason}: {Description}", reason, description);
        telemetry.MessagesDeadLettered.Add(1);
        await DeadLetterHelper.DeadLetterAsync(messageActions, message, reason, description, ct);
    }

    private static bool IsTransient(Exception ex) => ex switch
    {
        RequestFailedException rfe => rfe.Status is 408 or 429 || rfe.Status >= 500,
        ServiceBusException sbe => sbe.IsTransient,
        HttpRequestException => true,
        IOException => true,
        TimeoutException => true,
        TaskCanceledException => true,
        _ => false,
    };

    // what the registered transformers throw for corrupt payloads and missing settings
    private static bool IsTransformFailure(Exception ex) =>
        ex is JsonException or InvalidDataException or InvalidOperationException or XsltException or XmlException or ExpressionEvaluationException;
}

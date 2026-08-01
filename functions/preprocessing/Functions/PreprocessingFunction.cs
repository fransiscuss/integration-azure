using System.Collections.Concurrent;
using System.Diagnostics;
using Azure;
using Azure.Core;
using Azure.Messaging.ServiceBus;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Integration.Abstractions;
using Integration.Connectors.Crypto;
using Integration.Core.Messaging;
using Integration.Core.Telemetry;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Preprocessing.Options;
using Preprocessing.Processing;

namespace Preprocessing.Functions;

/// <summary>Service Bus trigger that PGP-decrypts the payload blob when the resolved
/// connector-instance config requires it, then forwards the envelope (with the cleartext
/// <see cref="PipelineEnvelope.Output"/> set, or unchanged on pass-through) to the output
/// queue. Transient failures are abandoned for the host to retry; poison and bad-config
/// messages are dead-lettered with a specific reason.</summary>
public sealed class PreprocessingFunction(
    PreprocessingConfigResolver configResolver,
    IConfiguration configuration,
    IPgpService pgp,
    TokenCredential credential,
    ServiceBusClient serviceBusClient,
    ConnectorTelemetry telemetry,
    ILogger<PreprocessingFunction> logger)
{
    private readonly ConcurrentDictionary<string, ServiceBusSender> _senders = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, BlobServiceClient> _blobAccounts = new(StringComparer.Ordinal);

    [Function("Preprocessing")]
    public async Task RunAsync(
        [ServiceBusTrigger("%Preprocessing:InputQueue%", Connection = "SERVICE_BUS_NAMESPACE")] ServiceBusReceivedMessage message,
        ServiceBusMessageActions messageActions,
        CancellationToken cancellationToken)
    {
        var envelope = EnvelopeSerializer.TryDeserialize(message.Body);
        if (envelope is null)
        {
            telemetry.MessagesDeadLettered.Add(1);
            await DeadLetterHelper.DeadLetterAsync(messageActions, message,
                "InvalidEnvelope", "message body is not a valid PipelineEnvelope", cancellationToken);
            return;
        }

        var fileName = Path.GetFileName(envelope.Source.Path);
        using var activity = telemetry.StartActivity("preprocessing.process",
            envelope.Publisher, envelope.InterfaceName, fileName.Length > 0 ? fileName : null);
        var started = Stopwatch.GetTimestamp();

        try
        {
            var options = await configResolver.ResolveAsync(envelope, cancellationToken);
            var privateKey = options.PrivateKeySettingName is not null
                ? configuration[options.PrivateKeySettingName]
                : null;
            var passphrase = options.PassphraseSettingName is not null
                ? configuration[options.PassphraseSettingName]
                : null;

            var decision = PreprocessingDecider.Decide(envelope, options, privateKey);
            if (decision.Action == PreprocessingAction.DeadLetter)
            {
                logger.LogWarning("Dead-lettering {EventId}: {Reason} — {Description}",
                    envelope.EventId, decision.DeadLetterReason, decision.DeadLetterDescription);
                telemetry.MessagesDeadLettered.Add(1);
                await DeadLetterHelper.DeadLetterAsync(messageActions, message,
                    decision.DeadLetterReason!, decision.DeadLetterDescription, cancellationToken);
                return;
            }

            if (decision.Action == PreprocessingAction.Decrypt)
            {
                envelope = await DecryptAndUploadAsync(envelope, options, privateKey!, passphrase, cancellationToken);
            }

            await ForwardAsync(envelope, options.OutputQueue, cancellationToken);
            telemetry.MessagesProcessed.Add(1);
            telemetry.ProcessingDuration.Record(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
        catch (InvalidConnectorConfigException ex)
        {
            logger.LogWarning("Dead-lettering {EventId}: InvalidConfig — {Message}", envelope.EventId, ex.Message);
            telemetry.MessagesDeadLettered.Add(1);
            await DeadLetterHelper.DeadLetterAsync(messageActions, message, "InvalidConfig", ex.Message, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested && IsTransient(ex))
        {
            // Abandon rather than retry in-process: the Service Bus lock should not be held
            // across backoff sleeps, so the host's redelivery (bounded by maxDeliveryCount)
            // is the retry mechanism.
            telemetry.MessagesRequeued.Add(1);
            logger.LogWarning(ex, "Transient failure processing {EventId}; abandoning for redelivery", envelope.EventId);
            await messageActions.AbandonMessageAsync(message, cancellationToken: cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            telemetry.MessagesDeadLettered.Add(1);
            logger.LogError(ex, "Poison message {EventId}; dead-lettering", envelope.EventId);
            await DeadLetterHelper.DeadLetterAsync(messageActions, message, "ProcessingFailed", ex.Message, cancellationToken);
        }
    }

    private async Task<PipelineEnvelope> DecryptAndUploadAsync(
        PipelineEnvelope envelope, PreprocessingOptions options, string privateKey, string? passphrase, CancellationToken ct)
    {
        var account = _blobAccounts.GetOrAdd(envelope.Source.AccountUri,
            static (uri, cred) => new BlobServiceClient(new Uri(uri), cred), credential);
        var sourceBlob = account.GetBlobContainerClient(envelope.Source.Container).GetBlobClient(envelope.Source.Path);
        var output = PreprocessingDecider.BuildOutputLocation(envelope, options);
        var targetBlob = account.GetBlobContainerClient(output.Container).GetBlobClient(output.Path);

        // Streamed end to end — the cleartext never sits in memory as a buffer.
        await using var cipherText = await sourceBlob.OpenReadAsync(new BlobOpenReadOptions(allowModifications: false), ct);
        await using (var clearText = await targetBlob.OpenWriteAsync(overwrite: true, cancellationToken: ct))
        {
            await pgp.DecryptAsync(cipherText, clearText, privateKey, passphrase, ct);
        }

        return envelope.WithOutput(output);
    }

    private async Task ForwardAsync(PipelineEnvelope envelope, string queueName, CancellationToken ct)
    {
        var sender = _senders.GetOrAdd(queueName, serviceBusClient.CreateSender);
        var outbound = new ServiceBusMessage(EnvelopeSerializer.Serialize(envelope))
        {
            MessageId = envelope.EventId, // native duplicate detection on the output queue
            ContentType = "application/json",
        };
        if (envelope.CorrelationId is not null)
        {
            outbound.CorrelationId = envelope.CorrelationId;
        }

        await sender.SendMessageAsync(outbound, ct);
    }

    private static bool IsTransient(Exception ex) => ex switch
    {
        RequestFailedException rfe => rfe.Status is 0 or 408 or 429 or >= 500,
        ServiceBusException sbe => sbe.IsTransient,
        IOException => true,
        TimeoutException => true,
        _ => false,
    };
}

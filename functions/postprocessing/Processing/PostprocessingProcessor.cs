using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Integration.Abstractions;
using Integration.Connectors.Crypto;
using Integration.Core.Ledger;
using Microsoft.Extensions.Options;
using Postprocessing.Options;

namespace Postprocessing.Processing;

/// <summary>The unit of work behind the queue trigger: PGP-encrypt the source payload for
/// the configured recipient, upload it next to the pipeline's output account, mark the
/// ledger <see cref="LedgerStatus.Ready"/> so <c>delivery</c>/<c>sender</c> may release it,
/// and forward the envelope. Every expected failure maps to a settlement decision
/// (<see cref="PostprocessingResult"/>) rather than an exception, so the Function only
/// translates outcomes into Service Bus calls.</summary>
public sealed class PostprocessingProcessor(
    IOptions<PostprocessingOptions> options,
    IPgpService pgp,
    IPipelineLedger ledger,
    ServiceBusSender outputSender,
    Func<Uri, BlobClient> blobClientFor)
{
    private static readonly JsonSerializerOptions EnvelopeJson = new(JsonSerializerDefaults.Web);

    public async Task<PostprocessingResult> ProcessAsync(PipelineEnvelope envelope, CancellationToken ct)
    {
        var config = options.Value;

        if (string.IsNullOrWhiteSpace(config.RecipientPublicKey))
        {
            return PostprocessingResult.DeadLetter(
                "MissingPublicKey",
                "Postprocessing:RecipientPublicKey is not set or the Key Vault reference resolved to an empty value");
        }

        var fileName = FileName(envelope.Source.Path);
        var ledgerId = LedgerIdFactory.CreateId(envelope.Publisher, envelope.InterfaceName, fileName);

        PipelineLedgerRecord? record;
        try
        {
            record = await ledger.FindAsync(ledgerId, LedgerIdFactory.PartitionKey(envelope.InterfaceName), ct);
        }
        catch (Exception ex) when (TransientClassifier.IsTransient(ex))
        {
            return PostprocessingResult.Abandon;
        }

        if (record is null)
        {
            // ingestion creates the row before this queue sees the envelope, so a miss means
            // the envelope was hand-built or routed wrongly — retrying will never fix it
            return PostprocessingResult.DeadLetter(
                "LedgerRecordMissing",
                $"no ledger record '{ledgerId}' for this envelope");
        }

        var output = new BlobLocation
        {
            AccountUri = config.OutputAccountEndpoint,
            Container = config.OutputContainer,
            Path = envelope.Source.Path + config.EncryptedFileSuffix,
        };

        Stream sourceStream;
        try
        {
            sourceStream = await blobClientFor(envelope.Source.ToUri()).OpenReadAsync(new BlobOpenReadOptions(false), ct);
        }
        catch (Exception ex) when (TransientClassifier.IsTransient(ex))
        {
            return PostprocessingResult.Abandon;
        }
        catch (Exception ex)
        {
            return PostprocessingResult.DeadLetter("SourceReadFailed", ex.Message);
        }

        using var encrypted = new MemoryStream();
        try
        {
            await using (sourceStream)
            {
                await pgp.EncryptAsync(sourceStream, encrypted, config.RecipientPublicKey, ct);
            }
        }
        catch (Exception ex) when (TransientClassifier.IsTransient(ex))
        {
            // a transient read can surface mid-stream from inside the encrypt call
            return PostprocessingResult.Abandon;
        }
        catch (Exception ex)
        {
            // deterministic for this key + payload pair, most often unusable key material
            return PostprocessingResult.DeadLetter("EncryptionFailed", ex.Message);
        }

        try
        {
            encrypted.Position = 0;
            await blobClientFor(output.ToUri()).UploadAsync(encrypted, overwrite: true, ct);
        }
        catch (Exception ex) when (TransientClassifier.IsTransient(ex))
        {
            return PostprocessingResult.Abandon;
        }
        catch (Exception ex)
        {
            return PostprocessingResult.DeadLetter("OutputWriteFailed", ex.Message);
        }

        try
        {
            await ledger.UpdateAsync(record with { Status = LedgerStatus.Ready, UpdatedAt = DateTimeOffset.UtcNow }, ct);
        }
        catch (Exception ex) when (TransientClassifier.IsTransient(ex) || ex is LedgerConcurrencyException)
        {
            // the upload above is idempotent (deterministic name, overwrite), so letting the
            // broker redeliver is safe and the record is re-read on the next attempt
            return PostprocessingResult.Abandon;
        }

        var forwarded = envelope.WithOutput(output);
        var message = new ServiceBusMessage(BinaryData.FromObjectAsJson(forwarded, EnvelopeJson))
        {
            MessageId = forwarded.EventId, // native duplicate detection on the output queue
            ContentType = "application/json",
            CorrelationId = forwarded.CorrelationId,
        };

        try
        {
            await outputSender.SendMessageAsync(message, ct);
        }
        catch (Exception ex) when (TransientClassifier.IsTransient(ex))
        {
            return PostprocessingResult.Abandon;
        }
        catch (Exception ex)
        {
            // e.g. MessagingEntityNotFound when OutputQueue is misconfigured
            return PostprocessingResult.DeadLetter("OutputSendFailed", ex.Message);
        }

        return PostprocessingResult.Completed(output);
    }

    private static string FileName(string path) => path[(path.LastIndexOf('/') + 1)..];
}

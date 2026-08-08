using Azure.Messaging;
using Azure.Storage.Blobs;
using Integration.Abstractions;
using Integration.Connectors.Http;
using Integration.Connectors.Sftp;
using Integration.Core.Ledger;
using Microsoft.Extensions.Options;
using Sender.Options;

namespace Sender.Delivery;

public enum SenderDecision
{
    Completed,
    /// <summary>Ledger already says Delivered — a redelivery of finished work.</summary>
    DuplicateSkipped,
    Abandon,
    DeadLetter,
}

public sealed record SenderResult(
    SenderDecision Decision,
    string? DeadLetterReason = null,
    string? DeadLetterDescription = null)
{
    public static readonly SenderResult Completed = new(SenderDecision.Completed);

    public static readonly SenderResult DuplicateSkipped = new(SenderDecision.DuplicateSkipped);

    public static readonly SenderResult Abandon = new(SenderDecision.Abandon);

    public static SenderResult DeadLetter(string reason, string description) =>
        new(SenderDecision.DeadLetter, reason, description);
}

/// <summary>The unit of work behind the trigger: duplicate-check the ledger, stream the
/// payload to SFTP with an atomic temp-name rename, drop the flag file, optionally publish a
/// completion event, and mark the ledger Delivered. Upload order is deliberate — the ledger
/// update is last, so a crash anywhere earlier is recovered by redelivery while a completed
/// upload is idempotent (deterministic name, overwrite).</summary>
public sealed class SenderProcessor(
    IOptions<SenderOptions> options,
    ISftpClient sftp,
    IPipelineLedger ledger,
    Func<Uri, BlobClient> blobClientFor,
    EventGridSinkClient? eventGrid)
{
    public async Task<SenderResult> ProcessAsync(PipelineEnvelope envelope, CancellationToken ct)
    {
        var opts = options.Value;
        var source = envelope.Output ?? envelope.Source;
        var fileName = source.Path.Split('/')[^1];
        var ledgerId = LedgerIdFactory.CreateId(envelope.Publisher, envelope.InterfaceName, fileName);
        var partitionKey = LedgerIdFactory.PartitionKey(envelope.InterfaceName);

        PipelineLedgerRecord? record;
        try
        {
            record = await ledger.FindAsync(ledgerId, partitionKey, ct);
        }
        catch (Exception ex) when (TransientClassifier.IsTransient(ex))
        {
            return SenderResult.Abandon;
        }

        if (record?.Status == LedgerStatus.Delivered)
        {
            return SenderResult.DuplicateSkipped;
        }

        var tokens = TokenTemplate.TokensWithFile(envelope.FileNameTokens, source.Path);
        var remoteName = TokenTemplate.Render(opts.FileNameTemplate, tokens);

        try
        {
            await using var content = await blobClientFor(source.ToUri()).OpenReadAsync(cancellationToken: ct);
            await sftp.UploadAtomicAsync(content, opts.RemoteDirectory, remoteName, ct);
            if (opts.FlagFile.Enabled)
            {
                await sftp.PutFlagFileAsync(opts.RemoteDirectory, remoteName, opts.FlagFile.Suffix, ct);
            }
        }
        catch (Exception ex) when (TransientClassifier.IsTransient(ex))
        {
            return SenderResult.Abandon;
        }
        catch (Exception ex)
        {
            // missing source blob or an SFTP path that will never exist — redelivery cannot help
            return SenderResult.DeadLetter("UploadFailed", ex.Message);
        }

        if (opts.EventGrid is not null && eventGrid is not null)
        {
            try
            {
                await eventGrid.PublishAsync(new CloudEvent(
                    opts.EventGrid.TopicEndpoint,
                    TokenTemplate.Render(opts.EventGrid.SubjectTemplate, tokens),
                    BinaryData.FromObjectAsJson(new
                    {
                        envelope.EventId,
                        envelope.Publisher,
                        envelope.InterfaceName,
                        remoteName,
                    }),
                    opts.EventGrid.EventType), ct);
            }
            catch (Exception ex) when (TransientClassifier.IsTransient(ex))
            {
                return SenderResult.Abandon;
            }
        }

        if (record is not null)
        {
            try
            {
                await ledger.UpdateAsync(record with { Status = LedgerStatus.Delivered, UpdatedAt = DateTimeOffset.UtcNow }, ct);
            }
            catch (Exception ex) when (TransientClassifier.IsTransient(ex) || ex is LedgerConcurrencyException)
            {
                return SenderResult.Abandon;
            }
        }

        return SenderResult.Completed;
    }
}

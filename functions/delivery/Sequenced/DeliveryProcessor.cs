using Azure.Storage.Blobs;
using Delivery.Options;
using Integration.Abstractions;
using Integration.Connectors.Sftp;
using Integration.Core.Ledger;
using Microsoft.Extensions.Options;

namespace Delivery.Sequenced;

public enum DeliveryDecision
{
    Completed,
    /// <summary>Not this file's turn (or not Ready yet) — a delayed copy was scheduled and
    /// the current message can complete.</summary>
    Requeued,
    /// <summary>Ledger already says Delivered — a redelivery of finished work.</summary>
    DuplicateSkipped,
    Abandon,
    DeadLetter,
}

public sealed record DeliveryResult(
    DeliveryDecision Decision,
    string? DeadLetterReason = null,
    string? DeadLetterDescription = null)
{
    public static readonly DeliveryResult Completed = new(DeliveryDecision.Completed);

    public static readonly DeliveryResult Requeued = new(DeliveryDecision.Requeued);

    public static readonly DeliveryResult DuplicateSkipped = new(DeliveryDecision.DuplicateSkipped);

    public static readonly DeliveryResult Abandon = new(DeliveryDecision.Abandon);

    public static DeliveryResult DeadLetter(string reason, string description) =>
        new(DeliveryDecision.DeadLetter, reason, description);
}

/// <summary>Sequenced SFTP delivery: a file may only be delivered when the ledger says it is
/// Ready <em>and</em> it is the oldest pending record for its interface. The requeue is a
/// broker-side scheduled message via the <paramref name="requeue"/> seam — never an
/// in-process sleep, which is what held the Service Bus lock in the source repo.</summary>
public sealed class DeliveryProcessor(
    IOptions<DeliveryOptions> options,
    ISftpClient sftp,
    IPipelineLedger ledger,
    Func<Uri, BlobClient> blobClientFor)
{
    public async Task<DeliveryResult> ProcessAsync(
        PipelineEnvelope envelope,
        Func<PipelineEnvelope, TimeSpan, CancellationToken, Task> requeue,
        CancellationToken ct)
    {
        var opts = options.Value;
        var source = envelope.Output ?? envelope.Source;
        var fileName = source.Path.Split('/')[^1];
        var partitionKey = LedgerIdFactory.PartitionKey(envelope.InterfaceName);
        var ledgerId = LedgerIdFactory.CreateId(envelope.Publisher, envelope.InterfaceName, fileName);

        PipelineLedgerRecord? record;
        PipelineLedgerRecord? oldest;
        try
        {
            record = await ledger.FindAsync(ledgerId, partitionKey, ct);
            oldest = record is null || record.Status != LedgerStatus.Ready
                ? null
                : await ledger.FindOldestPendingAsync(envelope.InterfaceName, ct);
        }
        catch (Exception ex) when (TransientClassifier.IsTransient(ex))
        {
            return DeliveryResult.Abandon;
        }

        if (record is null)
        {
            return DeliveryResult.DeadLetter(
                "LedgerRecordMissing", $"no ledger record '{ledgerId}' for this envelope");
        }

        if (record.Status == LedgerStatus.Delivered)
        {
            return DeliveryResult.DuplicateSkipped;
        }

        if (record.Status != LedgerStatus.Ready || oldest?.Id != record.Id)
        {
            await requeue(envelope, opts.RetryDelay, ct);
            return DeliveryResult.Requeued;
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
            return DeliveryResult.Abandon;
        }
        catch (Exception ex)
        {
            return DeliveryResult.DeadLetter("UploadFailed", ex.Message);
        }

        try
        {
            await ledger.UpdateAsync(record with { Status = LedgerStatus.Delivered, UpdatedAt = DateTimeOffset.UtcNow }, ct);
        }
        catch (Exception ex) when (TransientClassifier.IsTransient(ex) || ex is LedgerConcurrencyException)
        {
            return DeliveryResult.Abandon;
        }

        return DeliveryResult.Completed;
    }
}

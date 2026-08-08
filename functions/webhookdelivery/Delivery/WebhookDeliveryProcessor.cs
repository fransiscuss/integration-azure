using System.Text.Json.Nodes;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Integration.Abstractions;
using Integration.Core.Ledger;
using Microsoft.Extensions.Options;
using WebhookDelivery.Options;

namespace WebhookDelivery.Delivery;

/// <summary>Narrow seam over <c>Integration.Connectors.Http.AuthenticatedApiClient</c> so
/// the batching/ordering logic is unit-testable without HTTP. Returns the response status.</summary>
public interface IWebhookPoster
{
    public Task<int> PostAsync(JsonNode payload, CancellationToken ct);
}

public enum WebhookDecision
{
    Completed,
    DuplicateSkipped,
    Abandon,
    DeadLetter,
}

public sealed record WebhookResult(
    WebhookDecision Decision,
    string? DeadLetterReason = null,
    string? DeadLetterDescription = null)
{
    public static readonly WebhookResult Completed = new(WebhookDecision.Completed);

    public static readonly WebhookResult DuplicateSkipped = new(WebhookDecision.DuplicateSkipped);

    public static readonly WebhookResult Abandon = new(WebhookDecision.Abandon);

    public static WebhookResult DeadLetter(string reason, string description) =>
        new(WebhookDecision.DeadLetter, reason, description);
}

/// <summary>Posts the payload's parts to the configured webhook in order, then marks the
/// ledger Delivered. A JSON array payload is split into parts (see
/// <see cref="WebhookDeliveryOptions.BatchSize"/>); anything else is posted as a single part.
/// Posting stops at the first failure — ordering means a later part must never overtake an
/// earlier one.</summary>
public sealed class WebhookDeliveryProcessor(
    IOptions<WebhookDeliveryOptions> options,
    IWebhookPoster poster,
    IPipelineLedger ledger,
    Func<Uri, BlobClient> blobClientFor)
{
    public async Task<WebhookResult> ProcessAsync(PipelineEnvelope envelope, CancellationToken ct)
    {
        var opts = options.Value;
        var source = envelope.Output ?? envelope.Source;
        var fileName = source.Path.Split('/')[^1];
        var ledgerId = LedgerIdFactory.CreateId(envelope.Publisher, envelope.InterfaceName, fileName);

        PipelineLedgerRecord? record;
        JsonNode? payload;
        try
        {
            record = await ledger.FindAsync(ledgerId, LedgerIdFactory.PartitionKey(envelope.InterfaceName), ct);
            if (record?.Status == LedgerStatus.Delivered)
            {
                return WebhookResult.DuplicateSkipped;
            }

            await using var content = await blobClientFor(source.ToUri()).OpenReadAsync(new BlobOpenReadOptions(allowModifications: false), ct);
            payload = await JsonNode.ParseAsync(content, cancellationToken: ct);
        }
        catch (Exception ex) when (TransientClassifier.IsTransient(ex))
        {
            return WebhookResult.Abandon;
        }
        catch (Exception ex)
        {
            return WebhookResult.DeadLetter("SourceReadFailed", ex.Message);
        }

        if (payload is null)
        {
            return WebhookResult.DeadLetter("EmptyPayload", "payload parsed to null");
        }

        foreach (var part in Parts(payload, opts))
        {
            int status;
            try
            {
                status = await poster.PostAsync(part, ct);
            }
            catch (Exception ex) when (TransientClassifier.IsTransient(ex))
            {
                return WebhookResult.Abandon;
            }

            if (opts.SuccessStatusCodes.Contains(status))
            {
                continue;
            }

            return status is 429 or >= 500
                ? WebhookResult.Abandon
                : WebhookResult.DeadLetter(
                    "WebhookRejected", $"webhook responded {status}, which is not in successStatusCodes");
        }

        if (record is not null)
        {
            try
            {
                await ledger.UpdateAsync(record with { Status = LedgerStatus.Delivered, UpdatedAt = DateTimeOffset.UtcNow }, ct);
            }
            catch (Exception ex) when (TransientClassifier.IsTransient(ex) || ex is LedgerConcurrencyException)
            {
                return WebhookResult.Abandon;
            }
        }

        return WebhookResult.Completed;
    }

    /// <summary>How a payload becomes an ordered series of POSTs — public because it is the
    /// connector's batching contract, covered directly by unit tests.</summary>
    public static IEnumerable<JsonNode> Parts(JsonNode payload, WebhookDeliveryOptions opts)
    {
        var parts = payload is JsonArray array
            ? array.Select(e => e?.DeepClone() ?? JsonValue.Create(string.Empty)).ToList()
            : [payload];

        foreach (var chunk in parts.Chunk(opts.BatchSize))
        {
            JsonNode batched = chunk.Length == 1 ? chunk[0] : new JsonArray(chunk);
            yield return opts.WrapProperty is { } wrap
                ? new JsonObject { [wrap] = batched.ToJsonString() }
                : batched;
        }
    }
}

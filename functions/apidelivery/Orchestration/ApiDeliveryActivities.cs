using System.Text.Json.Nodes;
using ApiDelivery.Options;
using Azure.Storage.Blobs;
using Integration.Abstractions;
using Integration.Connectors.Http;
using Integration.Core.Ledger;
using Microsoft.Extensions.Options;

namespace ApiDelivery.Orchestration;

public sealed record PostPageInput(PipelineEnvelope Envelope, int Page);

public sealed record PostPageResult(int Page, int Records, int StatusCode, bool Terminal);

public sealed record UpdateStatusInput(PipelineEnvelope Envelope, LedgerStatus Status, string? FailureReason = null);

/// <summary>All I/O lives here, never in the orchestrator: page retrieval/posting and ledger
/// status writes. Activities may run more than once, so both the page POST and the ledger
/// update must tolerate replay — the API contract and the ledger's ETag update cover that.</summary>
public sealed class ApiDeliveryActivities(
    IOptions<ApiDeliveryOptions> options,
    AuthenticatedApiClient apiClient,
    IPipelineLedger ledger,
    Func<Uri, BlobClient> blobClientFor)
{
    public async Task<int> GetRecordCountAsync(PipelineEnvelope envelope, CancellationToken ct)
    {
        var records = await LoadRecordsAsync(envelope, ct);
        return records.Count;
    }

    public async Task<PostPageResult> PostPageAsync(PostPageInput input, CancellationToken ct)
    {
        var opts = options.Value;
        var records = await LoadRecordsAsync(input.Envelope, ct);
        var (skip, take) = PageCalculator.Slice(input.Page, opts.PageSize);
        var page = new JsonArray(records.Skip(skip).Take(take).Select(r => r.DeepClone()).ToArray());

        var response = await apiClient.PostJsonAsync(
            new Uri(opts.Endpoint.TrimEnd('/') + opts.PagePath, UriKind.Absolute), page, opts.Headers, ct);

        var status = (int)response.StatusCode;
        return new PostPageResult(
            input.Page,
            page.Count,
            status,
            !StatusClassifier.IsSuccess(status, opts.SuccessStatusCodes)
                && StatusClassifier.IsTerminal(status, opts.TerminalStatusCodes));
    }

    public async Task UpdateStatusAsync(UpdateStatusInput input, CancellationToken ct)
    {
        var source = input.Envelope.Output ?? input.Envelope.Source;
        var fileName = source.Path.Split('/')[^1];
        var id = LedgerIdFactory.CreateId(input.Envelope.Publisher, input.Envelope.InterfaceName, fileName);
        var partitionKey = LedgerIdFactory.PartitionKey(input.Envelope.InterfaceName);

        var record = await ledger.FindAsync(id, partitionKey, ct);
        if (record is null)
        {
            // the ledger row is created by subscription; a missing row here means the
            // orchestration was started by hand for an envelope ingestion never saw
            throw new InvalidOperationException($"no ledger record '{id}' for this delivery");
        }

        await ledger.UpdateAsync(record with
        {
            Status = input.Status,
            FailureReason = input.FailureReason,
            UpdatedAt = DateTimeOffset.UtcNow,
        }, ct);
    }

    private async Task<IReadOnlyList<JsonNode>> LoadRecordsAsync(PipelineEnvelope envelope, CancellationToken ct)
    {
        var source = envelope.Output ?? envelope.Source;
        await using var content = await blobClientFor(source.ToUri()).OpenReadAsync(
            new Azure.Storage.Blobs.Models.BlobOpenReadOptions(allowModifications: false), ct);
        var parsed = await JsonNode.ParseAsync(content, cancellationToken: ct);
        return parsed is JsonArray array
            ? array.Select(e => e?.DeepClone() ?? JsonValue.Create(string.Empty)).ToList()
            : [parsed ?? JsonValue.Create(string.Empty)];
    }
}

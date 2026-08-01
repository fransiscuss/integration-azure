using System.Net;
using System.Text.Json.Serialization;
using Integration.Abstractions;
using Microsoft.Azure.Cosmos;

namespace Integration.Core.Ledger;

/// <summary>Cosmos-backed <see cref="IPipelineLedger"/>. Concurrency is enforced with
/// <c>_etag</c> If-Match preconditions on every write, matching the source repo's
/// <c>accessCondition: { type: "IfMatch" }</c> pattern in <c>deliveryjde</c> — but applied
/// uniformly here instead of only in one of the twelve apps.</summary>
public sealed class CosmosPipelineLedger(Container container) : IPipelineLedger
{
    public async Task<PipelineLedgerRecord?> FindAsync(string id, string partitionKey, CancellationToken ct)
    {
        try
        {
            var response = await container.ReadItemAsync<LedgerDocument>(id, new PartitionKey(partitionKey), cancellationToken: ct);
            return response.Resource.ToRecord();
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<PipelineLedgerRecord?> TryCreateAsync(PipelineLedgerRecord record, CancellationToken ct)
    {
        try
        {
            var response = await container.CreateItemAsync(
                LedgerDocument.FromRecord(record), new PartitionKey(record.PartitionKey), cancellationToken: ct);
            return response.Resource.ToRecord();
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.Conflict)
        {
            return null;
        }
    }

    public async Task<PipelineLedgerRecord> UpdateAsync(PipelineLedgerRecord record, CancellationToken ct)
    {
        var options = new ItemRequestOptions { IfMatchEtag = record.ETag };
        try
        {
            var response = await container.ReplaceItemAsync(
                LedgerDocument.FromRecord(record), record.Id, new PartitionKey(record.PartitionKey), options, ct);
            return response.Resource.ToRecord();
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.PreconditionFailed)
        {
            throw new LedgerConcurrencyException(record.Id);
        }
    }

    public async Task<PipelineLedgerRecord?> FindOldestPendingAsync(string interfaceName, CancellationToken ct)
    {
        var query = new QueryDefinition(
                "SELECT TOP 1 * FROM c WHERE c.interfaceName = @interfaceName AND c.status != @delivered " +
                "AND c.status != @failed ORDER BY c.fileTimestamp ASC")
            .WithParameter("@interfaceName", interfaceName)
            .WithParameter("@delivered", nameof(LedgerStatus.Delivered))
            .WithParameter("@failed", nameof(LedgerStatus.Failed));

        using var iterator = container.GetItemQueryIterator<LedgerDocument>(
            query, requestOptions: new QueryRequestOptions { PartitionKey = new PartitionKey(interfaceName) });

        if (!iterator.HasMoreResults)
        {
            return null;
        }

        var page = await iterator.ReadNextAsync(ct);
        return page.FirstOrDefault()?.ToRecord();
    }

    private sealed record LedgerDocument
    {
        [JsonPropertyName("id")]
        public required string Id { get; init; }

        [JsonPropertyName("interfaceName")]
        public required string InterfaceName { get; init; }

        [JsonPropertyName("publisher")]
        public required string Publisher { get; init; }

        [JsonPropertyName("subscriber")]
        public string? Subscriber { get; init; }

        [JsonPropertyName("fileName")]
        public required string FileName { get; init; }

        [JsonPropertyName("fileTimestamp")]
        public DateTimeOffset? FileTimestamp { get; init; }

        [JsonPropertyName("status")]
        public required string Status { get; init; }

        [JsonPropertyName("failureReason")]
        public string? FailureReason { get; init; }

        [JsonPropertyName("createdAt")]
        public DateTimeOffset CreatedAt { get; init; }

        [JsonPropertyName("updatedAt")]
        public DateTimeOffset UpdatedAt { get; init; }

        [JsonPropertyName("_etag")]
        public string? ETag { get; init; }

        public static LedgerDocument FromRecord(PipelineLedgerRecord r) => new()
        {
            Id = r.Id,
            InterfaceName = r.PartitionKey,
            Publisher = r.Publisher,
            Subscriber = r.Subscriber,
            FileName = r.FileName,
            FileTimestamp = r.FileTimestamp,
            Status = r.Status.ToString(),
            FailureReason = r.FailureReason,
            CreatedAt = r.CreatedAt,
            UpdatedAt = r.UpdatedAt,
        };

        public PipelineLedgerRecord ToRecord() => new()
        {
            Id = Id,
            PartitionKey = InterfaceName,
            Publisher = Publisher,
            InterfaceName = InterfaceName,
            Subscriber = Subscriber,
            FileName = FileName,
            FileTimestamp = FileTimestamp,
            Status = Enum.Parse<LedgerStatus>(Status),
            FailureReason = FailureReason,
            CreatedAt = CreatedAt,
            UpdatedAt = UpdatedAt,
            ETag = ETag,
        };
    }
}

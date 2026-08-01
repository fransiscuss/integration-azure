using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Azure.Storage.Blobs;
using Json.Schema;

namespace Facade.Validation;

/// <summary>Loads and caches JSON Schemas referenced by route <c>validation.schemaRef</c>
/// entries from the same config container as the route table. Schema authors that want to
/// reject unknown properties set <c>additionalProperties: false</c> in the schema itself —
/// <see cref="ValidateAsync"/> does not inject that constraint dynamically.</summary>
public sealed class SchemaRegistry(BlobServiceClient blobServiceClient, string schemaContainer)
{
    private readonly ConcurrentDictionary<string, Lazy<Task<JsonSchema>>> _cache = new();

    public async Task<IReadOnlyList<string>> ValidateAsync(string schemaRef, JsonNode? instance, CancellationToken ct)
    {
        var schema = await ResolveAsync(schemaRef, ct);
        var results = schema.Evaluate(instance, new EvaluationOptions { OutputFormat = OutputFormat.List });

        if (results.IsValid)
        {
            return [];
        }

        return results.Details
            .Where(d => !d.IsValid && d.HasErrors)
            .SelectMany(d => d.Errors!.Select(e => $"{d.InstanceLocation}: {e.Value}"))
            .ToList();
    }

    private Task<JsonSchema> ResolveAsync(string schemaRef, CancellationToken ct) =>
        _cache.GetOrAdd(schemaRef, key => new Lazy<Task<JsonSchema>>(() => LoadAsync(key, ct))).Value;

    private async Task<JsonSchema> LoadAsync(string schemaRef, CancellationToken ct)
    {
        var client = blobServiceClient.GetBlobContainerClient(schemaContainer).GetBlobClient(schemaRef);
        var download = await client.DownloadContentAsync(cancellationToken: ct);
        return JsonSchema.FromText(download.Value.Content.ToString());
    }
}

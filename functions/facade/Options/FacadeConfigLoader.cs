using System.Text.Json;
using Azure.Core;
using Azure.Storage.Blobs;
using YamlDotNet.Serialization;

namespace Facade.Options;

/// <summary>Loads the facade route table from a blob (YAML or JSON) into
/// <see cref="FacadeOptions"/>. Unlike the connector-instance config used by the pipeline
/// connectors (flattened into <c>IConfiguration</c> by <c>BlobConfigurationProvider</c>),
/// the route table is deserialized directly into a strongly-typed tree — its shape (a
/// polymorphic sink list nested under a list of routes) doesn't flatten cleanly into
/// colon-separated keys.</summary>
public sealed class FacadeConfigLoader(BlobServiceClient blobServiceClient)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new SinkConfigJsonConverter(), new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public async Task<FacadeOptions> LoadAsync(string container, string blobName, CancellationToken ct)
    {
        var client = blobServiceClient.GetBlobContainerClient(container).GetBlobClient(blobName);
        var download = await client.DownloadContentAsync(cancellationToken: ct);
        var text = download.Value.Content.ToString();

        var json = blobName.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            ? text
            : YamlToJson(text);

        return JsonSerializer.Deserialize<FacadeOptions>(json, JsonOptions)
            ?? throw new InvalidOperationException($"facade config blob '{blobName}' deserialized to null");
    }

    private static string YamlToJson(string yaml)
    {
        var deserializer = new DeserializerBuilder().Build();
        var yamlObject = deserializer.Deserialize<object?>(yaml);
        return JsonSerializer.Serialize(yamlObject);
    }
}

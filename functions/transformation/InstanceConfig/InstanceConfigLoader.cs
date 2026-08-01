using System.Text.Json;
using Azure.Core;
using Azure.Storage.Blobs;
using Integration.Abstractions;
using YamlDotNet.Serialization;

namespace Transformation.Config;

public interface IInstanceConfigLoader
{
    public Task<TransformationInstanceConfig> LoadAsync(PipelineEnvelope envelope, CancellationToken ct);
}

/// <summary>Resolves the envelope's <c>ConfigBlobUri</c> once per invocation rather than
/// trusting a config copy embedded in the message, so a config change applies to messages
/// already in flight. Transient download failures bubble up and the function abandons;
/// anything structural becomes an <see cref="InstanceConfigException"/>.</summary>
public sealed class BlobInstanceConfigLoader(TokenCredential credential) : IInstanceConfigLoader
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public async Task<TransformationInstanceConfig> LoadAsync(PipelineEnvelope envelope, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(envelope.ConfigBlobUri))
        {
            throw new InstanceConfigException("envelope carries no ConfigBlobUri");
        }

        var client = new BlobClient(new Uri(envelope.ConfigBlobUri), credential);
        var download = await client.DownloadContentAsync(ct);
        var text = download.Value.Content.ToString();

        TransformationInstanceConfig? config;
        try
        {
            var json = envelope.ConfigBlobUri.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                ? text
                : YamlToJson(text);
            config = JsonSerializer.Deserialize<TransformationInstanceConfig>(json, JsonOptions);
        }
        catch (Exception ex) when (ex is JsonException or YamlDotNet.Core.YamlException)
        {
            throw new InstanceConfigException($"instance config at {envelope.ConfigBlobUri} could not be parsed", ex);
        }

        if (config is null)
        {
            throw new InstanceConfigException($"instance config at {envelope.ConfigBlobUri} deserialized to null");
        }

        Require(config.Transformer.Name, "transformer.name");
        Require(config.Output.Container, "output.container");
        Require(config.Output.PathTemplate, "output.pathTemplate");
        Require(config.Output.Queue, "output.queue");
        return config;
    }

    private static void Require(string? value, string key)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InstanceConfigException($"instance config is missing required setting '{key}'");
        }
    }

    private static string YamlToJson(string yaml)
    {
        var deserializer = new DeserializerBuilder().Build();
        var yamlObject = deserializer.Deserialize<object?>(yaml);
        return JsonSerializer.Serialize(yamlObject);
    }
}

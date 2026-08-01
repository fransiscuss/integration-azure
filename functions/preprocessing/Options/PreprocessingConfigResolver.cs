using System.Collections.Concurrent;
using System.Text.Json;
using Azure;
using Azure.Core;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using FluentValidation;
using Integration.Abstractions;
using Microsoft.Extensions.Options;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Preprocessing.Options;

/// <summary>Resolves the effective options for one invocation: app settings as the base,
/// overlaid with the connector-instance config blob the envelope references. Resolved
/// configs are cached by blob URI + ETag, so steady-state messages with an ETag-pinned
/// envelope cost no extra storage read.</summary>
public sealed class PreprocessingConfigResolver(
    IOptions<PreprocessingOptions> baseOptions,
    IValidator<PreprocessingOptions> validator,
    TokenCredential credential)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly ConcurrentDictionary<string, PreprocessingOptions> _cache = new(StringComparer.Ordinal);

    public async Task<PreprocessingOptions> ResolveAsync(PipelineEnvelope envelope, CancellationToken ct)
    {
        if (envelope.ConfigBlobUri is null)
        {
            return baseOptions.Value;
        }

        // Without an ETag the blob can change under the cache entry, so only pinned
        // resolutions are cached.
        var cacheKey = $"{envelope.ConfigBlobUri}|{envelope.ConfigETag}";
        if (envelope.ConfigETag is not null && _cache.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        var blob = new BlobClient(new Uri(envelope.ConfigBlobUri), credential);
        BlobDownloadResult download;
        try
        {
            download = await blob.DownloadContentAsync(ct);
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
            throw new InvalidConnectorConfigException($"config blob not found: {envelope.ConfigBlobUri}");
        }

        var merged = PreprocessingOptionsMerger.Merge(baseOptions.Value, Parse(download.Content.ToString(), blob.Name));

        var validation = validator.Validate(merged);
        if (!validation.IsValid)
        {
            throw new InvalidConnectorConfigException(
                $"config blob '{envelope.ConfigBlobUri}' is invalid: {string.Join("; ", validation.Errors.Select(e => e.ErrorMessage))}");
        }

        if (envelope.ConfigETag is not null)
        {
            _cache[cacheKey] = merged;
        }

        return merged;
    }

    private static PreprocessingConfigOverrides Parse(string text, string blobName)
    {
        try
        {
            var json = blobName.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                ? text
                : JsonSerializer.Serialize(new DeserializerBuilder()
                    .WithNamingConvention(CamelCaseNamingConvention.Instance)
                    .Build()
                    .Deserialize<object?>(text));
            return JsonSerializer.Deserialize<PreprocessingConfigOverrides>(json, JsonOptions) ?? new PreprocessingConfigOverrides();
        }
        catch (Exception ex) when (ex is JsonException or YamlException)
        {
            throw new InvalidConnectorConfigException($"config blob '{blobName}' could not be parsed: {ex.Message}");
        }
    }
}

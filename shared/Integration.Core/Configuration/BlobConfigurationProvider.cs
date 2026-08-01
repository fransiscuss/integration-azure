using System.Text.Json;
using System.Text.Json.Nodes;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Microsoft.Extensions.Configuration;
using YamlDotNet.Serialization;

namespace Integration.Core.Configuration;

public sealed class BlobConfigurationProvider : ConfigurationProvider, IDisposable
{
    private readonly BlobConfigurationSource _source;
    private readonly BlobClient _client;
    private readonly PeriodicTimer _timer;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _pollLoop;
    private ETag? _etag;

    public BlobConfigurationProvider(BlobConfigurationSource source)
    {
        _source = source;
        _client = new BlobClient(source.BlobUri, source.Credential);
        _timer = new PeriodicTimer(source.PollInterval);
        _pollLoop = Task.Run(PollLoopAsync);
    }

    public override void Load() => LoadOnceAsync().GetAwaiter().GetResult();

    private async Task PollLoopAsync()
    {
        try
        {
            while (await _timer.WaitForNextTickAsync(_cts.Token))
            {
                if (await TryReloadAsync())
                {
                    OnReload();
                }
            }
        }
        catch (OperationCanceledException)
        {
            // disposal
        }
    }

    private async Task LoadOnceAsync()
    {
        await TryReloadAsync(force: true);
    }

    private async Task<bool> TryReloadAsync(bool force = false)
    {
        BlobDownloadResult download;
        try
        {
            var conditions = force || _etag is null
                ? null
                : new BlobRequestConditions { IfNoneMatch = _etag };
            download = await _client.DownloadContentAsync(new BlobDownloadOptions { Conditions = conditions }, _cts.Token);
        }
        catch (RequestFailedException ex) when (ex.Status == 304)
        {
            return false;
        }

        if (!force && download.Details.ETag == _etag)
        {
            return false;
        }

        _etag = download.Details.ETag;
        var text = download.Content.ToString();
        var node = _client.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            ? JsonNode.Parse(text)
            : YamlToJson(text);

        Data = ConfigurationFlattener.Flatten(node, _source.SectionPrefix);
        return true;
    }

    private static JsonNode? YamlToJson(string yaml)
    {
        var deserializer = new DeserializerBuilder().Build();
        var yamlObject = deserializer.Deserialize<object?>(yaml);
        var json = JsonSerializer.Serialize(yamlObject);
        return JsonNode.Parse(json);
    }

    public void Dispose()
    {
        _cts.Cancel();
        try
        {
            _pollLoop.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
            // best-effort shutdown
        }

        _timer.Dispose();
        _cts.Dispose();
    }
}

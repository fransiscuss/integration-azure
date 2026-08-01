using Azure.Core;
using Azure.Storage.Blobs;
using Integration.Abstractions;

namespace Transformation.Processing;

public interface IPayloadStore
{
    public Task DownloadIntoAsync(BlobLocation location, Stream destination, CancellationToken ct);

    public Task UploadAsync(BlobLocation location, Stream content, CancellationToken ct);
}

/// <summary>Blob access keyed off the account/container/path carried by the envelope and the
/// instance config, so no storage account is hard-wired into the connector.</summary>
public sealed class BlobPayloadStore(TokenCredential credential) : IPayloadStore
{
    public async Task DownloadIntoAsync(BlobLocation location, Stream destination, CancellationToken ct)
    {
        var client = new BlobClient(location.ToUri(), credential);
        var response = await client.DownloadStreamingAsync(cancellationToken: ct);
        await response.Value.Content.CopyToAsync(destination, ct);
    }

    public async Task UploadAsync(BlobLocation location, Stream content, CancellationToken ct)
    {
        var client = new BlobClient(location.ToUri(), credential);
        await client.UploadAsync(content, overwrite: true, ct);
    }
}

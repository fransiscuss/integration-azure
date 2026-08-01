using System.Collections.Concurrent;
using Azure.Core;
using Azure.Storage.Blobs;
using Integration.Abstractions;

namespace Decompress.Processing;

/// <summary><see cref="BlobServiceClient"/> per account URI, cached — which account an
/// envelope points at is only known per message.</summary>
public sealed class AzureBlobStore(TokenCredential credential) : IBlobStore
{
    private readonly ConcurrentDictionary<string, BlobServiceClient> _clients = new(StringComparer.OrdinalIgnoreCase);

    public async Task<Stream> OpenReadAsync(BlobLocation location, CancellationToken ct)
    {
        var response = await BlobClient(location).DownloadStreamingAsync(cancellationToken: ct);
        return response.Value.Content;
    }

    public async Task UploadAsync(BlobLocation location, Stream content, CancellationToken ct) =>
        await BlobClient(location).UploadAsync(content, overwrite: true, ct);

    private BlobClient BlobClient(BlobLocation location) =>
        _clients.GetOrAdd(location.AccountUri, uri => new BlobServiceClient(new Uri(uri), credential))
            .GetBlobContainerClient(location.Container)
            .GetBlobClient(location.Path);
}

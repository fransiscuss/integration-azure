using Integration.Abstractions;

namespace Decompress.Processing;

/// <summary>Narrow blob IO surface so the processor's decision logic is unit-testable
/// without the Azure SDK. Source archives can live in any account, so locations are taken
/// per call rather than binding one <c>BlobServiceClient</c> at startup.</summary>
public interface IBlobStore
{
    public Task<Stream> OpenReadAsync(BlobLocation location, CancellationToken ct);

    public Task UploadAsync(BlobLocation location, Stream content, CancellationToken ct);
}

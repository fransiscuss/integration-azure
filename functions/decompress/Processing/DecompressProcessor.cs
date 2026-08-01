using System.Security.Cryptography;
using System.Text;
using Azure;
using Decompress.Options;
using Integration.Abstractions;
using Integration.Connectors.Archive;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Decompress.Processing;

/// <summary>Downloads the archive an envelope points at, streams each entry to the temp
/// container, and emits one child envelope per entry. Publish happens only after the whole
/// archive extracted cleanly — publishing inside the entry callback would leave downstream
/// connectors working entries of an archive that later turned out to be corrupt.</summary>
public sealed class DecompressProcessor(
    IBlobStore blobs,
    IArchiveService archive,
    IOptions<DecompressOptions> options,
    ILogger<DecompressProcessor> logger)
{
    // Service Bus caps MessageId at 128 chars, and each child's EventId becomes its MessageId.
    private const int MaxEventIdLength = 128;

    public async Task<DecompressResult> ProcessAsync(
        PipelineEnvelope envelope,
        Func<PipelineEnvelope, CancellationToken, Task> publishEntry,
        CancellationToken ct)
    {
        await using var archiveStream = await OpenSourceAsync(envelope, ct);
        if (archiveStream is null)
        {
            return DecompressResult.DeadLetter(
                DeadLetterReasons.SourceBlobNotFound,
                $"source blob {envelope.Source.ToUri()} does not exist");
        }

        var outputs = new List<EntryOutput>();
        try
        {
            await archive.DecompressAsync(archiveStream, options.Value.Limits, async (entry, entryCt) =>
            {
                var location = OutputLocation(envelope, entry.Name);
                await blobs.UploadAsync(location, entry.Content, entryCt);
                outputs.Add(new EntryOutput(entry.Name, location));
            }, ct);
        }
        catch (ArchiveLimitExceededException ex)
        {
            // Guard violations are permanent: redelivery cannot change the archive's bytes.
            return DecompressResult.DeadLetter(DeadLetterReasons.ArchiveLimitExceeded, ex.Message);
        }
        catch (InvalidDataException ex)
        {
            // Corrupt or non-zip payload — permanent for the same reason.
            return DecompressResult.DeadLetter(DeadLetterReasons.InvalidArchive, ex.Message);
        }

        foreach (var output in outputs)
        {
            await publishEntry(EntryEnvelope(envelope, output), ct);
        }

        return DecompressResult.Processed(outputs.Count);
    }

    private async Task<Stream?> OpenSourceAsync(PipelineEnvelope envelope, CancellationToken ct)
    {
        try
        {
            return await blobs.OpenReadAsync(envelope.Source, ct);
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
            if (logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning("source blob {Source} not found for event {EventId}", envelope.Source.ToUri(), envelope.EventId);
            }

            return null;
        }
    }

    /// <summary>Entries land under a folder named after the source archive, so two archives
    /// containing same-named entries cannot overwrite each other. The temp container lives in
    /// the same account as the archive.</summary>
    private BlobLocation OutputLocation(PipelineEnvelope envelope, string entryName)
    {
        var output = options.Value.Output;
        var archiveName = Path.GetFileNameWithoutExtension(envelope.Source.Path);
        var (container, path) = BlobLocation.Rationalise(output.Container, $"{output.PathPrefix}{archiveName}/{entryName}");
        return new BlobLocation { AccountUri = envelope.Source.AccountUri, Container = container, Path = path };
    }

    private static PipelineEnvelope EntryEnvelope(PipelineEnvelope source, EntryOutput entry) =>
        new()
        {
            EventId = EntryEventId(source.EventId, entry.EntryName),
            Publisher = source.Publisher,
            InterfaceName = source.InterfaceName,
            Subscriber = source.Subscriber,
            FileNameTokens = source.FileNameTokens,
            Source = entry.Location,
            ConfigBlobUri = source.ConfigBlobUri,
            ConfigETag = source.ConfigETag,
            CorrelationId = source.CorrelationId,
        };

    private static string EntryEventId(string parentEventId, string entryName)
    {
        var combined = $"{parentEventId}:{entryName}";
        if (combined.Length <= MaxEventIdLength)
        {
            return combined;
        }

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(entryName)));
        return $"{parentEventId}:{hash[..16].ToLowerInvariant()}";
    }

    private sealed record EntryOutput(string EntryName, BlobLocation Location);
}

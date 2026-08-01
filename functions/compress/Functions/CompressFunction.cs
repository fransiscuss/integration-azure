using System.Collections.Concurrent;
using System.Diagnostics;
using Azure.Core;
using Azure.Messaging.ServiceBus;
using Azure.Storage.Blobs;
using Compress.Options;
using Integration.Abstractions;
using Integration.Connectors.Archive;
using Integration.Core.Messaging;
using Integration.Core.Telemetry;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Options;

namespace Compress.Functions;

/// <summary>Zips the envelope's source payload and forwards it. Malformed envelopes are
/// dead-lettered (they can never succeed); anything else is left to the runtime, which
/// abandons the message so the host retries up to the queue's maxDeliveryCount.</summary>
public sealed class CompressFunction(
    IOptions<CompressOptions> options,
    IArchiveService archive,
    ServiceBusClient serviceBus,
    TokenCredential credential,
    ConnectorTelemetry telemetry)
{
    private readonly ConcurrentDictionary<string, ServiceBusSender> _senders = new();

    [Function("Compress")]
    public async Task Run(
        [ServiceBusTrigger("%INPUT_QUEUE%", Connection = "SERVICE_BUS_NAMESPACE")] ServiceBusReceivedMessage message,
        ServiceBusMessageActions actions,
        CancellationToken ct)
    {
        PipelineEnvelope? envelope;
        try
        {
            envelope = message.Body.ToObjectFromJson<PipelineEnvelope>();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await DeadLetterHelper.DeadLetterAsync(actions, message, "InvalidEnvelope", ex.Message, ct);
            telemetry.MessagesDeadLettered.Add(1);
            return;
        }

        if (envelope is null)
        {
            await DeadLetterHelper.DeadLetterAsync(actions, message, "InvalidEnvelope", "body deserialised to null", ct);
            telemetry.MessagesDeadLettered.Add(1);
            return;
        }

        var sw = Stopwatch.StartNew();
        using var activity = telemetry.StartActivity(
            "compress", envelope.Publisher, envelope.InterfaceName, envelope.Source.Path.Split('/')[^1]);

        var opts = options.Value;
        var tokens = TokenTemplate.TokensWithFile(envelope.FileNameTokens, envelope.Source.Path);
        var entryName = TokenTemplate.Render(opts.EntryNameTemplate, tokens);
        var outputPath = TokenTemplate.Render(opts.OutputPathTemplate, tokens);

        var sourceBlob = new BlobClient(envelope.Source.ToUri(), credential);
        await using var input = await sourceBlob.OpenReadAsync(cancellationToken: ct);
        var entryBytes = new MemoryStream();
        await input.CopyToAsync(entryBytes, ct);
        entryBytes.Position = 0;

        await using var zip = new MemoryStream();
        await archive.CompressAsync([new ArchiveEntryContent(entryName, entryBytes)], zip, ct);
        zip.Position = 0;

        var output = new BlobLocation
        {
            AccountUri = envelope.Source.AccountUri,
            Container = opts.OutputContainer,
            Path = outputPath,
        };
        var outputBlob = new BlobClient(output.ToUri(), credential);
        await outputBlob.UploadAsync(zip, overwrite: true, ct);

        var sender = _senders.GetOrAdd(opts.OutputQueue, serviceBus.CreateSender);
        await sender.SendMessageAsync(
            new ServiceBusMessage(BinaryData.FromObjectAsJson(envelope.WithOutput(output)))
            {
                MessageId = envelope.EventId,
            },
            ct);

        telemetry.MessagesProcessed.Add(1);
        telemetry.ProcessingDuration.Record(sw.Elapsed.TotalMilliseconds);
    }
}

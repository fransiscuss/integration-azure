using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Integration.Abstractions;
using Integration.Transform;
using Transformation.Config;

namespace Transformation.Processing;

/// <summary>The unit of work behind the trigger: resolve instance config and transformer,
/// concatenate the configured inputs, transform, upload, forward the updated envelope.
/// Exception taxonomy lives in <c>TransformationFunction</c> — this type just lets them
/// bubble.</summary>
public sealed class TransformationProcessor(
    IInstanceConfigLoader configLoader,
    TransformerRegistry registry,
    IPayloadStore payloadStore,
    ServiceBusClient serviceBusClient,
    EnvelopeTemplateRenderer renderer)
{
    private static readonly JsonSerializerOptions EnvelopeJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public async Task ProcessAsync(PipelineEnvelope envelope, CancellationToken ct)
    {
        var config = await configLoader.LoadAsync(envelope, ct);

        // resolved before any I/O so an unknown name dead-letters without touching storage
        var transformer = registry.Resolve(config.Transformer.Name);

        var outputPath = renderer.Render(config.Output.PathTemplate, envelope);
        var (container, path) = BlobLocation.Rationalise(config.Output.Container, outputPath);
        var outputLocation = new BlobLocation
        {
            AccountUri = config.Output.AccountUri ?? envelope.Source.AccountUri,
            Container = container,
            Path = path,
        };

        using var input = new MemoryStream();
        foreach (var location in InputLocations(envelope, config))
        {
            await payloadStore.DownloadIntoAsync(location, input, ct);
        }

        input.Position = 0;

        using var transformed = new MemoryStream();
        await transformer.TransformAsync(input, transformed, new TransformContext
        {
            Properties = config.Transformer.Settings,
            FileNameTokens = envelope.FileNameTokens,
        }, ct);
        transformed.Position = 0;

        await payloadStore.UploadAsync(outputLocation, transformed, ct);

        var sender = serviceBusClient.CreateSender(config.Output.Queue);
        await sender.SendMessageAsync(
            new ServiceBusMessage(BinaryData.FromObjectAsJson(envelope.WithOutput(outputLocation), EnvelopeJsonOptions))
            {
                MessageId = envelope.EventId, // native duplicate detection on the output queue
                ContentType = "application/json",
            },
            ct);
    }

    private IEnumerable<BlobLocation> InputLocations(PipelineEnvelope envelope, TransformationInstanceConfig config)
    {
        if (config.Inputs.Count == 0)
        {
            yield return envelope.Source;
            yield break;
        }

        foreach (var template in config.Inputs)
        {
            var (container, path) = BlobLocation.Rationalise(envelope.Source.Container, renderer.Render(template, envelope));
            yield return new BlobLocation
            {
                AccountUri = envelope.Source.AccountUri,
                Container = container,
                Path = path,
            };
        }
    }
}

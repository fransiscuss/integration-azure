using Azure.Messaging.ServiceBus;
using Integration.Abstractions;
using Integration.Transform;
using NSubstitute;
using Shouldly;
using Transformation.Config;
using Transformation.Processing;
using Xunit;

namespace Transformation.Tests;

public sealed class TransformationProcessorTests
{
    private readonly IInstanceConfigLoader _configLoader = Substitute.For<IInstanceConfigLoader>();
    private readonly IPayloadStore _payloadStore = Substitute.For<IPayloadStore>();
    private readonly FakeTransformer _transformer = new();
    private readonly ServiceBusClient _serviceBus = Substitute.For<ServiceBusClient>();
    private readonly ServiceBusSender _sender = Substitute.For<ServiceBusSender>();
    private readonly TransformationProcessor _processor;

    public TransformationProcessorTests()
    {
        _serviceBus.CreateSender(Arg.Any<string>()).Returns(_sender);
        _processor = new TransformationProcessor(
            _configLoader,
            new TransformerRegistry([_transformer]),
            _payloadStore,
            _serviceBus,
            new EnvelopeTemplateRenderer(new Integration.Core.Expressions.ExpressionEvaluator()));
    }

    [Fact]
    public async Task UnknownTransformerThrowsBeforeTouchingStorage()
    {
        _configLoader.LoadAsync(Arg.Any<PipelineEnvelope>(), Arg.Any<CancellationToken>())
            .Returns(Config with { Transformer = new TransformerConfig { Name = "Nope" } });

        await Should.ThrowAsync<KeyNotFoundException>(() =>
            _processor.ProcessAsync(Envelope(), CancellationToken.None));

        await _payloadStore.DidNotReceive().DownloadIntoAsync(
            Arg.Any<BlobLocation>(), Arg.Any<Stream>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HappyPathTransformsUploadsAndForwards()
    {
        _configLoader.LoadAsync(Arg.Any<PipelineEnvelope>(), Arg.Any<CancellationToken>())
            .Returns(Config);
        _payloadStore.DownloadIntoAsync(Arg.Any<BlobLocation>(), Arg.Any<Stream>(), Arg.Any<CancellationToken>())
            .Returns(async ci =>
            {
                var bytes = "a,b"u8.ToArray();
                await ((Stream)ci[1]).WriteAsync(bytes);
            });

        ServiceBusMessage? sent = null;
        _sender.SendMessageAsync(Arg.Any<ServiceBusMessage>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                sent = (ServiceBusMessage)ci[0];
                return Task.CompletedTask;
            });

        await _processor.ProcessAsync(Envelope(), CancellationToken.None);

        _transformer.ReceivedProperties.ShouldBe(Config.Transformer.Settings);
        await _payloadStore.Received(1).UploadAsync(
            Arg.Is<BlobLocation>(l => l.Container == "transformed" && l.Path == "partner-a/invoices/INV_1.json"),
            Arg.Any<Stream>(), Arg.Any<CancellationToken>());
        sent.ShouldNotBeNull();
        sent.MessageId.ShouldBe("evt-1");
    }

    [Fact]
    public async Task ConfiguredInputsAreConcatenatedInOrder()
    {
        _configLoader.LoadAsync(Arg.Any<PipelineEnvelope>(), Arg.Any<CancellationToken>())
            .Returns(Config with { Inputs = ["parts/${$.tokens.ts}.a", "parts/${$.tokens.ts}.b"] });
        var downloaded = new List<string>();
        _payloadStore.DownloadIntoAsync(Arg.Any<BlobLocation>(), Arg.Any<Stream>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                downloaded.Add(((BlobLocation)ci[0]).Path);
                return Task.CompletedTask;
            });

        await _processor.ProcessAsync(Envelope(), CancellationToken.None);

        downloaded.ShouldBe(["parts/t1.a", "parts/t1.b"]);
    }

    private static TransformationInstanceConfig Config => new()
    {
        Transformer = new TransformerConfig
        {
            Name = "Fake",
            Settings = new Dictionary<string, string> { ["map.id"] = "$.id" },
        },
        Output = new OutputConfig
        {
            Container = "transformed",
            PathTemplate = "${$.publisher}/${$.interface}/${$.fileName}.json",
            Queue = "compress-in",
        },
    };

    private static PipelineEnvelope Envelope() => new()
    {
        EventId = "evt-1",
        Publisher = "partner-a",
        InterfaceName = "invoices",
        FileNameTokens = new Dictionary<string, string> { ["ts"] = "t1" },
        Source = new BlobLocation
        {
            AccountUri = "https://st.blob.core.windows.net",
            Container = "decompressed-temp",
            Path = "drops/INV_1",
        },
    };

    private sealed class FakeTransformer : ITransformer
    {
        public string Name => "Fake";

        public IReadOnlyDictionary<string, string>? ReceivedProperties { get; private set; }

        public Task TransformAsync(Stream input, Stream output, TransformContext context, CancellationToken ct)
        {
            ReceivedProperties = context.Properties;
            return input.CopyToAsync(output, ct);
        }
    }
}

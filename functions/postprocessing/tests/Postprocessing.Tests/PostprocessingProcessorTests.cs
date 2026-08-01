using System.Net;
using System.Text;
using System.Text.Json;
using Azure;
using Azure.Core;
using Azure.Messaging.ServiceBus;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Integration.Abstractions;
using Integration.Connectors.Crypto;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Postprocessing.Options;
using Postprocessing.Processing;
using Shouldly;
using Xunit;

namespace Postprocessing.Tests;

public class PostprocessingProcessorTests
{
    private static readonly Uri SourceUri = new("https://src.blob.core.windows.net/in/dir/file.csv");
    private static readonly Uri OutputUri = new("https://out.blob.core.windows.net/encrypted/dir/file.csv.pgp");
    private static readonly JsonSerializerOptions EnvelopeJson = new(JsonSerializerDefaults.Web);

    private readonly IPgpService pgp = Substitute.For<IPgpService>();
    private readonly IPipelineLedger ledger = Substitute.For<IPipelineLedger>();
    private readonly ServiceBusSender sender = Substitute.For<ServiceBusSender>();
    private readonly BlobClient sourceBlob = Substitute.For<BlobClient>();
    private readonly BlobClient outputBlob = Substitute.For<BlobClient>();
    private readonly PostprocessingOptions options = new()
    {
        InputQueue = "compress-output",
        OutputQueue = "delivery",
        OutputAccountEndpoint = "https://out.blob.core.windows.net",
        OutputContainer = "encrypted",
        RecipientPublicKey = "-----BEGIN PGP PUBLIC KEY BLOCK-----fake-----END PGP PUBLIC KEY BLOCK-----",
    };

    private PostprocessingProcessor CreateProcessor(PostprocessingOptions? overrides = null) => new(
        Microsoft.Extensions.Options.Options.Create(overrides ?? options),
        pgp,
        ledger,
        sender,
        uri => uri == SourceUri ? sourceBlob : outputBlob);

    private static PipelineEnvelope CreateEnvelope() => new()
    {
        EventId = "evt-1",
        Publisher = "acme",
        InterfaceName = "invoices",
        Source = new BlobLocation
        {
            AccountUri = "https://src.blob.core.windows.net",
            Container = "in",
            Path = "dir/file.csv",
        },
        CorrelationId = "corr-1",
    };

    private static PipelineLedgerRecord CreateRecord() => new()
    {
        Id = "acme:invoices:file.csv",
        PartitionKey = "invoices",
        Publisher = "acme",
        InterfaceName = "invoices",
        FileName = "file.csv",
        Status = LedgerStatus.InProgress,
        CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-5),
        UpdatedAt = DateTimeOffset.UtcNow.AddMinutes(-5),
        ETag = "etag-1",
    };

    private void ArrangeSourceReadable(string content)
    {
        sourceBlob.OpenReadAsync(Arg.Any<BlobOpenReadOptions>(), Arg.Any<CancellationToken>())
            .Returns(_ => new MemoryStream(Encoding.UTF8.GetBytes(content)));

        // fake encryption copies plaintext through so upload content is observable
        pgp.EncryptAsync(Arg.Any<Stream>(), Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                ((Stream)call[0]).CopyTo((Stream)call[1]);
                return Task.CompletedTask;
            });
    }

    [Fact]
    public async Task Happy_path_encrypts_uploads_marks_ready_and_forwards_the_envelope()
    {
        ArrangeSourceReadable("invoice-payload");
        ledger.FindAsync("acme:invoices:file.csv", "invoices", Arg.Any<CancellationToken>())
            .Returns(CreateRecord());

        string? uploaded = null;
        outputBlob.UploadAsync(Arg.Any<Stream>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                uploaded = new StreamReader((Stream)call[0]).ReadToEnd();
                return Task.FromResult(Azure.Response.FromValue<BlobContentInfo>(null!, new FakeResponse()));
            });

        ServiceBusMessage? sent = null;
        sender.SendMessageAsync(Arg.Any<ServiceBusMessage>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                sent = (ServiceBusMessage)call[0];
                return Task.CompletedTask;
            });

        var result = await CreateProcessor().ProcessAsync(CreateEnvelope(), CancellationToken.None);

        result.Decision.ShouldBe(PostprocessingDecision.Completed);
        result.Output.ShouldNotBeNull();
        result.Output.AccountUri.ShouldBe("https://out.blob.core.windows.net");
        result.Output.Container.ShouldBe("encrypted");
        result.Output.Path.ShouldBe("dir/file.csv.pgp");

        uploaded.ShouldBe("invoice-payload");

        await ledger.Received(1).UpdateAsync(
            Arg.Is<PipelineLedgerRecord>(r =>
                r.Id == "acme:invoices:file.csv" &&
                r.Status == LedgerStatus.Ready &&
                r.ETag == "etag-1"),
            Arg.Any<CancellationToken>());

        sent.ShouldNotBeNull();
        sent.MessageId.ShouldBe("evt-1");
        sent.CorrelationId.ShouldBe("corr-1");
        var forwarded = sent.Body.ToObjectFromJson<PipelineEnvelope>(EnvelopeJson);
        forwarded.ShouldNotBeNull();
        forwarded.EventId.ShouldBe("evt-1");
        forwarded.Source.Path.ShouldBe("dir/file.csv");
        forwarded.Output.ShouldNotBeNull();
        forwarded.Output.Path.ShouldBe("dir/file.csv.pgp");
        forwarded.Output.Container.ShouldBe("encrypted");
    }

    [Fact]
    public async Task Missing_public_key_dead_letters_without_touching_any_dependency()
    {
        var result = await CreateProcessor(options with { RecipientPublicKey = null! }).ProcessAsync(CreateEnvelope(), CancellationToken.None);

        result.Decision.ShouldBe(PostprocessingDecision.DeadLetter);
        result.DeadLetterReason.ShouldBe("MissingPublicKey");

        await ledger.DidNotReceive().FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await pgp.DidNotReceive().EncryptAsync(Arg.Any<Stream>(), Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await ledger.DidNotReceive().UpdateAsync(Arg.Any<PipelineLedgerRecord>(), Arg.Any<CancellationToken>());
        await sender.DidNotReceive().SendMessageAsync(Arg.Any<ServiceBusMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Blank_public_key_dead_letters_the_same_way()
    {
        var result = await CreateProcessor(options with { RecipientPublicKey = "   " }).ProcessAsync(CreateEnvelope(), CancellationToken.None);

        result.Decision.ShouldBe(PostprocessingDecision.DeadLetter);
        result.DeadLetterReason.ShouldBe("MissingPublicKey");
    }

    [Fact]
    public async Task Missing_ledger_record_dead_letters_since_retrying_cannot_create_it()
    {
        ArrangeSourceReadable("invoice-payload");
        ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((PipelineLedgerRecord?)null);

        var result = await CreateProcessor().ProcessAsync(CreateEnvelope(), CancellationToken.None);

        result.Decision.ShouldBe(PostprocessingDecision.DeadLetter);
        result.DeadLetterReason.ShouldBe("LedgerRecordMissing");

        await pgp.DidNotReceive().EncryptAsync(Arg.Any<Stream>(), Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await sender.DidNotReceive().SendMessageAsync(Arg.Any<ServiceBusMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Transient_source_read_abandons_for_broker_redelivery()
    {
        ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(CreateRecord());
        sourceBlob.OpenReadAsync(Arg.Any<BlobOpenReadOptions>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new RequestFailedException(429, "throttled"));

        var result = await CreateProcessor().ProcessAsync(CreateEnvelope(), CancellationToken.None);

        result.Decision.ShouldBe(PostprocessingDecision.Abandon);
        await ledger.DidNotReceive().UpdateAsync(Arg.Any<PipelineLedgerRecord>(), Arg.Any<CancellationToken>());
        await sender.DidNotReceive().SendMessageAsync(Arg.Any<ServiceBusMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Missing_source_blob_dead_letters_as_source_read_failed()
    {
        ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(CreateRecord());
        sourceBlob.OpenReadAsync(Arg.Any<BlobOpenReadOptions>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new RequestFailedException(404, "blob not found"));

        var result = await CreateProcessor().ProcessAsync(CreateEnvelope(), CancellationToken.None);

        result.Decision.ShouldBe(PostprocessingDecision.DeadLetter);
        result.DeadLetterReason.ShouldBe("SourceReadFailed");
    }

    [Fact]
    public async Task Unusable_key_material_dead_letters_as_encryption_failed()
    {
        ArrangeSourceReadable("invoice-payload");
        ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(CreateRecord());
        pgp.EncryptAsync(Arg.Any<Stream>(), Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ArgumentException("no public key found in key ring"));

        var result = await CreateProcessor().ProcessAsync(CreateEnvelope(), CancellationToken.None);

        result.Decision.ShouldBe(PostprocessingDecision.DeadLetter);
        result.DeadLetterReason.ShouldBe("EncryptionFailed");

        await outputBlob.DidNotReceive().UploadAsync(Arg.Any<Stream>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
        await ledger.DidNotReceive().UpdateAsync(Arg.Any<PipelineLedgerRecord>(), Arg.Any<CancellationToken>());
        await sender.DidNotReceive().SendMessageAsync(Arg.Any<ServiceBusMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Transient_ledger_read_abandons()
    {
        ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new CosmosException("service unavailable", HttpStatusCode.ServiceUnavailable, 0, "", 0));

        var result = await CreateProcessor().ProcessAsync(CreateEnvelope(), CancellationToken.None);

        result.Decision.ShouldBe(PostprocessingDecision.Abandon);
    }

    [Fact]
    public async Task Ledger_concurrency_conflict_abandons_so_the_record_is_re_read()
    {
        ArrangeSourceReadable("invoice-payload");
        ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(CreateRecord());
        ledger.UpdateAsync(Arg.Any<PipelineLedgerRecord>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new LedgerConcurrencyException("acme:invoices:file.csv"));

        var result = await CreateProcessor().ProcessAsync(CreateEnvelope(), CancellationToken.None);

        result.Decision.ShouldBe(PostprocessingDecision.Abandon);
        await sender.DidNotReceive().SendMessageAsync(Arg.Any<ServiceBusMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Misconfigured_output_queue_dead_letters_on_send()
    {
        ArrangeSourceReadable("invoice-payload");
        ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(CreateRecord());
        sender.SendMessageAsync(Arg.Any<ServiceBusMessage>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ServiceBusException("entity missing", ServiceBusFailureReason.MessagingEntityNotFound));

        var result = await CreateProcessor().ProcessAsync(CreateEnvelope(), CancellationToken.None);

        result.Decision.ShouldBe(PostprocessingDecision.DeadLetter);
        result.DeadLetterReason.ShouldBe("OutputSendFailed");
    }

    // Azure.Response is abstract with no public ctor; only needed so UploadAsync returns non-null
    private sealed class FakeResponse : Azure.Response
    {
        public override int Status => 201;

        public override string ReasonPhrase => "Created";

        public override Stream? ContentStream { get => null; set { } }

        public override string ClientRequestId { get => "test"; set { } }

        public override void Dispose()
        {
        }

        protected override bool ContainsHeader(string name) => false;

        protected override IEnumerable<HttpHeader> EnumerateHeaders() => [];

        protected override bool TryGetHeader(string name, out string? value)
        {
            value = null;
            return false;
        }

        protected override bool TryGetHeaderValues(string name, out IEnumerable<string>? values)
        {
            values = null;
            return false;
        }
    }
}

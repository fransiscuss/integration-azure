using System.Text;
using System.Text.Json.Nodes;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Integration.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using WebhookDelivery.Delivery;
using WebhookDelivery.Options;
using Xunit;

namespace WebhookDelivery.Tests;

public sealed class WebhookDeliveryProcessorTests
{
    private readonly IWebhookPoster _poster = Substitute.For<IWebhookPoster>();
    private readonly IPipelineLedger _ledger = Substitute.For<IPipelineLedger>();
    private readonly BlobClient _blob = Substitute.For<BlobClient>();

    [Fact]
    public async Task ArrayPayloadPostsEachPartInOrder()
    {
        ArrangePayload("[{\"n\":1},{\"n\":2},{\"n\":3}]");
        _ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Record(LedgerStatus.Ready));
        _poster.PostAsync(Arg.Any<JsonNode>(), Arg.Any<CancellationToken>()).Returns(200);

        var result = await Processor().ProcessAsync(Envelope(), CancellationToken.None);

        result.Decision.ShouldBe(WebhookDecision.Completed);
        Received.InOrder(async () =>
        {
            await _poster.PostAsync(Arg.Is<JsonNode>(n => n["n"]!.GetValue<int>() == 1), Arg.Any<CancellationToken>());
            await _poster.PostAsync(Arg.Is<JsonNode>(n => n["n"]!.GetValue<int>() == 2), Arg.Any<CancellationToken>());
            await _poster.PostAsync(Arg.Is<JsonNode>(n => n["n"]!.GetValue<int>() == 3), Arg.Any<CancellationToken>());
        });
        await _ledger.Received(1).UpdateAsync(
            Arg.Is<PipelineLedgerRecord>(r => r.Status == LedgerStatus.Delivered),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RejectionStopsTheBatchSoLaterPartsNeverOvertake()
    {
        ArrangePayload("[{\"n\":1},{\"n\":2}]");
        _ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Record(LedgerStatus.Ready));
        _poster.PostAsync(Arg.Any<JsonNode>(), Arg.Any<CancellationToken>()).Returns(400);

        var result = await Processor().ProcessAsync(Envelope(), CancellationToken.None);

        result.Decision.ShouldBe(WebhookDecision.DeadLetter);
        result.DeadLetterReason.ShouldBe("WebhookRejected");
        await _poster.Received(1).PostAsync(Arg.Any<JsonNode>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ServerErrorAbandonsForRedelivery()
    {
        ArrangePayload("{\"n\":1}");
        _ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Record(LedgerStatus.Ready));
        _poster.PostAsync(Arg.Any<JsonNode>(), Arg.Any<CancellationToken>()).Returns(503);

        var result = await Processor().ProcessAsync(Envelope(), CancellationToken.None);

        result.Decision.ShouldBe(WebhookDecision.Abandon);
    }

    [Fact]
    public async Task AlreadyDeliveredSkipsPosting()
    {
        ArrangePayload("{\"n\":1}");
        _ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Record(LedgerStatus.Delivered));

        var result = await Processor().ProcessAsync(Envelope(), CancellationToken.None);

        result.Decision.ShouldBe(WebhookDecision.DuplicateSkipped);
        await _poster.DidNotReceive().PostAsync(Arg.Any<JsonNode>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void PartsHonourBatchSizeAndWrapProperty()
    {
        var payload = JsonNode.Parse("[1,2,3,4,5]")!;
        var opts = new WebhookDeliveryOptions { Endpoint = "https://x", BatchSize = 2, WrapProperty = "text" };

        var parts = WebhookDeliveryProcessor.Parts(payload, opts).Select(p => p.ToJsonString()).ToList();

        parts.ShouldBe(["{\"text\":\"[1,2]\"}", "{\"text\":\"[3,4]\"}", "{\"text\":\"5\"}"]);
    }

    [Fact]
    public void NonArrayPayloadIsASinglePart()
    {
        var payload = JsonNode.Parse("{\"a\":1}")!;

        WebhookDeliveryProcessor.Parts(payload, new WebhookDeliveryOptions { Endpoint = "https://x" })
            .Single().ToJsonString().ShouldBe("{\"a\":1}");
    }

    private void ArrangePayload(string json)
    {
        _blob.OpenReadAsync(Arg.Any<BlobOpenReadOptions>(), Arg.Any<CancellationToken>())
            .Returns(new MemoryStream(Encoding.UTF8.GetBytes(json)));
    }

    private WebhookDeliveryProcessor Processor() => new(
        Microsoft.Extensions.Options.Options.Create(new WebhookDeliveryOptions { Endpoint = "https://webhook.example.com" }),
        _poster,
        _ledger,
        _ => _blob);

    private static PipelineLedgerRecord Record(LedgerStatus status) => new()
    {
        Id = "partner-a:notices:file.json",
        PartitionKey = "notices",
        Publisher = "partner-a",
        InterfaceName = "notices",
        FileName = "file.json",
        Status = status,
        CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-5),
        UpdatedAt = DateTimeOffset.UtcNow.AddMinutes(-5),
        ETag = "etag-1",
    };

    private static PipelineEnvelope Envelope() => new()
    {
        EventId = "evt-1",
        Publisher = "partner-a",
        InterfaceName = "notices",
        Source = new BlobLocation
        {
            AccountUri = "https://st.blob.core.windows.net",
            Container = "out",
            Path = "dir/file.json",
        },
    };
}

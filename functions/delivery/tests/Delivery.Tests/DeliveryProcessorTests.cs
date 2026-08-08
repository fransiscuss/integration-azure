using System.Text;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Delivery.Options;
using Delivery.Sequenced;
using Integration.Abstractions;
using Integration.Connectors.Sftp;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using Xunit;

namespace Delivery.Tests;

public sealed class DeliveryProcessorTests
{
    private readonly ISftpClient _sftp = Substitute.For<ISftpClient>();
    private readonly IPipelineLedger _ledger = Substitute.For<IPipelineLedger>();
    private readonly BlobClient _blob = Substitute.For<BlobClient>();

    public DeliveryProcessorTests()
    {
        _blob.OpenReadAsync(Arg.Any<BlobOpenReadOptions>(), Arg.Any<CancellationToken>())
            .Returns(new MemoryStream(Encoding.UTF8.GetBytes("payload")));
    }

    [Fact]
    public async Task NotReadyIsRequeuedNotDelivered()
    {
        _ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Record(LedgerStatus.InProgress));

        var requeues = 0;
        var result = await Processor().ProcessAsync(Envelope(), (_, _, _) =>
        {
            requeues++;
            return Task.CompletedTask;
        }, CancellationToken.None);

        result.Decision.ShouldBe(DeliveryDecision.Requeued);
        requeues.ShouldBe(1);
        await _sftp.DidNotReceive().UploadAtomicAsync(
            Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReadyButNotOldestIsRequeued()
    {
        _ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Record(LedgerStatus.Ready));
        _ledger.FindOldestPendingAsync("invoices", Arg.Any<CancellationToken>())
            .Returns(Record(LedgerStatus.Ready) with { Id = "partner-a:invoices:older.csv" });

        var result = await Processor().ProcessAsync(Envelope(), static (_, _, _) => Task.CompletedTask, CancellationToken.None);

        result.Decision.ShouldBe(DeliveryDecision.Requeued);
        await _sftp.DidNotReceive().UploadAtomicAsync(
            Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReadyAndOldestIsDelivered()
    {
        _ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Record(LedgerStatus.Ready));
        _ledger.FindOldestPendingAsync("invoices", Arg.Any<CancellationToken>())
            .Returns(Record(LedgerStatus.Ready));

        var result = await Processor().ProcessAsync(Envelope(), static (_, _, _) => Task.CompletedTask, CancellationToken.None);

        result.Decision.ShouldBe(DeliveryDecision.Completed);
        await _sftp.Received(1).UploadAtomicAsync(
            Arg.Any<Stream>(), "/inbound", "file.csv", Arg.Any<CancellationToken>());
        await _ledger.Received(1).UpdateAsync(
            Arg.Is<PipelineLedgerRecord>(r => r.Status == LedgerStatus.Delivered),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AlreadyDeliveredIsSkipped()
    {
        _ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Record(LedgerStatus.Delivered));

        var result = await Processor().ProcessAsync(Envelope(), static (_, _, _) => Task.CompletedTask, CancellationToken.None);

        result.Decision.ShouldBe(DeliveryDecision.DuplicateSkipped);
    }

    [Fact]
    public async Task MissingLedgerRecordDeadLetters()
    {
        _ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((PipelineLedgerRecord?)null);

        var result = await Processor().ProcessAsync(Envelope(), static (_, _, _) => Task.CompletedTask, CancellationToken.None);

        result.Decision.ShouldBe(DeliveryDecision.DeadLetter);
        result.DeadLetterReason.ShouldBe("LedgerRecordMissing");
    }

    [Fact]
    public async Task TransientLedgerFailureAbandons()
    {
        _ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Throws(new RequestFailedException(429, "throttled"));

        var result = await Processor().ProcessAsync(Envelope(), static (_, _, _) => Task.CompletedTask, CancellationToken.None);

        result.Decision.ShouldBe(DeliveryDecision.Abandon);
    }

    private DeliveryProcessor Processor() => new(
        Microsoft.Extensions.Options.Options.Create(new DeliveryOptions
        {
            RemoteDirectory = "/inbound",
            Sftp = new Delivery.Options.SftpOptions { Host = "sftp.example.com", Username = "u", Password = "p" },
        }),
        _sftp,
        _ledger,
        _ => _blob);

    private static PipelineLedgerRecord Record(LedgerStatus status) => new()
    {
        Id = "partner-a:invoices:file.csv",
        PartitionKey = "invoices",
        Publisher = "partner-a",
        InterfaceName = "invoices",
        FileName = "file.csv",
        Status = status,
        CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-5),
        UpdatedAt = DateTimeOffset.UtcNow.AddMinutes(-5),
        ETag = "etag-1",
    };

    private static PipelineEnvelope Envelope() => new()
    {
        EventId = "evt-1",
        Publisher = "partner-a",
        InterfaceName = "invoices",
        Source = new BlobLocation
        {
            AccountUri = "https://st.blob.core.windows.net",
            Container = "encrypted",
            Path = "dir/file.csv",
        },
    };
}

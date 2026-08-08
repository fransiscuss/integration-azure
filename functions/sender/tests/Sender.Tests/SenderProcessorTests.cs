using System.Text;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Integration.Abstractions;
using Integration.Connectors.Sftp;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Sender.Delivery;
using Sender.Options;
using Shouldly;
using Xunit;

namespace Sender.Tests;

public sealed class SenderProcessorTests
{
    private readonly ISftpClient _sftp = Substitute.For<ISftpClient>();
    private readonly IPipelineLedger _ledger = Substitute.For<IPipelineLedger>();
    private readonly BlobClient _blob = Substitute.For<BlobClient>();

    public SenderProcessorTests()
    {
        _blob.OpenReadAsync(Arg.Any<BlobOpenReadOptions>(), Arg.Any<CancellationToken>())
            .Returns(new MemoryStream(Encoding.UTF8.GetBytes("payload")));
    }

    [Fact]
    public async Task AlreadyDeliveredSkipsTheUpload()
    {
        _ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Record(LedgerStatus.Delivered));

        var result = await Processor().ProcessAsync(Envelope(), CancellationToken.None);

        result.Decision.ShouldBe(SenderDecision.DuplicateSkipped);
        await _sftp.DidNotReceive().UploadAtomicAsync(
            Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HappyPathUploadsFlagsAndMarksDelivered()
    {
        _ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Record(LedgerStatus.Ready));

        var result = await Processor().ProcessAsync(Envelope(), CancellationToken.None);

        result.Decision.ShouldBe(SenderDecision.Completed);
        await _sftp.Received(1).UploadAtomicAsync(
            Arg.Any<Stream>(), "/inbound", "file.csv", Arg.Any<CancellationToken>());
        await _sftp.Received(1).PutFlagFileAsync("/inbound", "file.csv", ".flg", Arg.Any<CancellationToken>());
        await _ledger.Received(1).UpdateAsync(
            Arg.Is<PipelineLedgerRecord>(r => r.Status == LedgerStatus.Delivered && r.ETag == "etag-1"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TransientUploadFailureAbandons()
    {
        _ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Record(LedgerStatus.Ready));
        _sftp.UploadAtomicAsync(Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Throws(new RequestFailedException(503, "throttled"));

        var result = await Processor().ProcessAsync(Envelope(), CancellationToken.None);

        result.Decision.ShouldBe(SenderDecision.Abandon);
    }

    [Fact]
    public async Task PermanentUploadFailureDeadLetters()
    {
        _ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Record(LedgerStatus.Ready));
        _sftp.UploadAtomicAsync(Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Throws(new RequestFailedException(404, "no such directory"));

        var result = await Processor().ProcessAsync(Envelope(), CancellationToken.None);

        result.Decision.ShouldBe(SenderDecision.DeadLetter);
        result.DeadLetterReason.ShouldBe("UploadFailed");
    }

    [Fact]
    public async Task MissingLedgerRecordStillUploadsButSkipsTheStatusUpdate()
    {
        _ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((PipelineLedgerRecord?)null);

        var result = await Processor().ProcessAsync(Envelope(), CancellationToken.None);

        result.Decision.ShouldBe(SenderDecision.Completed);
        await _sftp.Received(1).UploadAtomicAsync(
            Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _ledger.DidNotReceive().UpdateAsync(Arg.Any<PipelineLedgerRecord>(), Arg.Any<CancellationToken>());
    }

    private SenderProcessor Processor(SenderOptions? overrides = null) => new(
        Microsoft.Extensions.Options.Options.Create(overrides ?? Options()),
        _sftp,
        _ledger,
        _ => _blob,
        eventGrid: null);

    private static SenderOptions Options() => new()
    {
        RemoteDirectory = "/inbound",
        Sftp = new SftpOptions { Host = "sftp.example.com", Username = "u", Password = "p" },
        FlagFile = new FlagFileOptions { Enabled = true },
    };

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

public sealed class SenderOptionsValidatorTests
{
    private readonly SenderOptionsValidator _validator = new();

    [Fact]
    public void PasswordAndPrivateKeyAreMutuallyExclusive()
    {
        var withBoth = _validator.Validate(new SenderOptions
        {
            RemoteDirectory = "/in",
            Sftp = new SftpOptions { Host = "h", Username = "u", Password = "p", PrivateKey = "k" },
        });
        withBoth.IsValid.ShouldBeFalse();

        var withNeither = _validator.Validate(new SenderOptions
        {
            RemoteDirectory = "/in",
            Sftp = new SftpOptions { Host = "h", Username = "u" },
        });
        withNeither.IsValid.ShouldBeFalse();
    }

    [Fact]
    public void PassphraseRequiresAPrivateKey()
    {
        var result = _validator.Validate(new SenderOptions
        {
            RemoteDirectory = "/in",
            Sftp = new SftpOptions { Host = "h", Username = "u", Password = "p", Passphrase = "x" },
        });

        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.PropertyName == "Sftp.Passphrase");
    }

    [Fact]
    public void EventGridSectionMustBeCompleteWhenPresent()
    {
        var result = _validator.Validate(new SenderOptions
        {
            RemoteDirectory = "/in",
            Sftp = new SftpOptions { Host = "h", Username = "u", Password = "p" },
            EventGrid = new EventGridOptions { TopicEndpoint = "", EventType = "" },
        });

        result.IsValid.ShouldBeFalse();
    }
}

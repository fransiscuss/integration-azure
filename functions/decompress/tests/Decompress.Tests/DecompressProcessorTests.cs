using System.Text;
using Azure;
using Decompress.Options;
using Decompress.Processing;
using Integration.Abstractions;
using Integration.Connectors.Archive;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using Xunit;

namespace Decompress.Tests;

public sealed class DecompressProcessorTests
{
    private readonly IBlobStore _blobs = Substitute.For<IBlobStore>();
    private readonly IArchiveService _archive = Substitute.For<IArchiveService>();
    private readonly DecompressProcessor _processor;

    public DecompressProcessorTests()
    {
        _processor = new DecompressProcessor(_blobs, _archive, Microsoft.Extensions.Options.Options.Create(new DecompressOptions
        {
            Output = new OutputOptions { Container = "temp", PathPrefix = "work/", Queue = "transform-in" },
        }), NullLogger<DecompressProcessor>.Instance);
    }

    [Fact]
    public async Task MissingSourceBlobDeadLetters()
    {
        _blobs.OpenReadAsync(Arg.Any<BlobLocation>(), Arg.Any<CancellationToken>())
            .Throws(new RequestFailedException(404, "not found"));

        var result = await _processor.ProcessAsync(Envelope(), static (_, _) => Task.CompletedTask, CancellationToken.None);

        result.Outcome.ShouldBe(DecompressOutcome.DeadLetter);
        result.DeadLetterReason.ShouldBe(DeadLetterReasons.SourceBlobNotFound);
    }

    [Fact]
    public async Task ArchiveGuardViolationDeadLetters()
    {
        OpenValidArchive();
        _archive.DecompressAsync(Arg.Any<Stream>(), Arg.Any<ArchiveLimits>(), Arg.Any<Func<ArchiveEntryContent, CancellationToken, Task>>(), Arg.Any<CancellationToken>())
            .Throws(new ArchiveLimitExceededException("ratio 500:1"));

        var result = await _processor.ProcessAsync(Envelope(), static (_, _) => Task.CompletedTask, CancellationToken.None);

        result.DeadLetterReason.ShouldBe(DeadLetterReasons.ArchiveLimitExceeded);
    }

    [Fact]
    public async Task CorruptArchiveDeadLetters()
    {
        OpenValidArchive();
        _archive.DecompressAsync(Arg.Any<Stream>(), Arg.Any<ArchiveLimits>(), Arg.Any<Func<ArchiveEntryContent, CancellationToken, Task>>(), Arg.Any<CancellationToken>())
            .Throws(new InvalidDataException("not a zip"));

        var result = await _processor.ProcessAsync(Envelope(), static (_, _) => Task.CompletedTask, CancellationToken.None);

        result.DeadLetterReason.ShouldBe(DeadLetterReasons.InvalidArchive);
    }

    [Fact]
    public async Task EachEntryIsUploadedThenPublished()
    {
        OpenValidArchive();
        _archive.DecompressAsync(Arg.Any<Stream>(), Arg.Any<ArchiveLimits>(), Arg.Any<Func<ArchiveEntryContent, CancellationToken, Task>>(), Arg.Any<CancellationToken>())
            .Returns(async ci =>
            {
                var onEntry = ci.Arg<Func<ArchiveEntryContent, CancellationToken, Task>>();
                await onEntry(new ArchiveEntryContent("a.csv", new MemoryStream(Encoding.UTF8.GetBytes("a"))), CancellationToken.None);
                await onEntry(new ArchiveEntryContent("b.csv", new MemoryStream(Encoding.UTF8.GetBytes("b"))), CancellationToken.None);
            });

        var published = new List<PipelineEnvelope>();
        var result = await _processor.ProcessAsync(Envelope(), (e, _) =>
        {
            published.Add(e);
            return Task.CompletedTask;
        }, CancellationToken.None);

        result.Outcome.ShouldBe(DecompressOutcome.Processed);
        result.EntriesExtracted.ShouldBe(2);
        published.Count.ShouldBe(2);
        published.Select(e => e.Source.Container).ShouldAllBe(c => c == "temp");
        published.Select(e => e.Source.Path).ShouldContain(p => p.StartsWith("work/orders/"));
        published.Select(e => e.EventId).Distinct().Count().ShouldBe(2);
        published.ShouldAllBe(e => e.EventId.StartsWith("evt-1:"));
    }

    [Fact]
    public async Task VeryLongEntryNamesKeepEventIdUnderServiceBusLimit()
    {
        OpenValidArchive();
        var longName = new string('x', 200) + ".csv";
        _archive.DecompressAsync(Arg.Any<Stream>(), Arg.Any<ArchiveLimits>(), Arg.Any<Func<ArchiveEntryContent, CancellationToken, Task>>(), Arg.Any<CancellationToken>())
            .Returns(async ci =>
            {
                var onEntry = ci.Arg<Func<ArchiveEntryContent, CancellationToken, Task>>();
                await onEntry(new ArchiveEntryContent(longName, new MemoryStream()), CancellationToken.None);
            });

        var published = new List<PipelineEnvelope>();
        await _processor.ProcessAsync(Envelope(), (e, _) =>
        {
            published.Add(e);
            return Task.CompletedTask;
        }, CancellationToken.None);

        published[0].EventId.Length.ShouldBeLessThanOrEqualTo(128);
    }

    private void OpenValidArchive() =>
        _blobs.OpenReadAsync(Arg.Any<BlobLocation>(), Arg.Any<CancellationToken>())
            .Returns(new MemoryStream(Encoding.UTF8.GetBytes("zip-bytes")));

    private static PipelineEnvelope Envelope() => new()
    {
        EventId = "evt-1",
        Publisher = "partner-a",
        InterfaceName = "invoices",
        Source = new BlobLocation { AccountUri = "https://st.blob.core.windows.net", Container = "inbound", Path = "drops/orders.zip" },
    };
}

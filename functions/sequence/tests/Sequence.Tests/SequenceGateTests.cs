using Azure;
using Integration.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Sequence.Gate;
using Shouldly;
using Xunit;

namespace Sequence.Tests;

public sealed class SequenceGateTests
{
    private readonly IPipelineLedger _ledger = Substitute.For<IPipelineLedger>();
    private readonly SequenceGate _gate;

    public SequenceGateTests()
    {
        _gate = new SequenceGate(_ledger);
    }

    [Fact]
    public async Task OldestPendingIsReleased()
    {
        _ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Record(LedgerStatus.Ready));
        _ledger.FindOldestPendingAsync("invoices", Arg.Any<CancellationToken>())
            .Returns(Record(LedgerStatus.Ready));

        var result = await _gate.EvaluateAsync(Envelope(), CancellationToken.None);

        result.Decision.ShouldBe(GateDecision.Release);
    }

    [Fact]
    public async Task AnOlderPendingRecordHolds()
    {
        _ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Record(LedgerStatus.Ready));
        _ledger.FindOldestPendingAsync("invoices", Arg.Any<CancellationToken>())
            .Returns(Record(LedgerStatus.InProgress) with { Id = "partner-a:invoices:older.csv" });

        var result = await _gate.EvaluateAsync(Envelope(), CancellationToken.None);

        result.Decision.ShouldBe(GateDecision.Hold);
    }

    [Fact]
    public async Task TerminalRecordIsReleasedAgain()
    {
        _ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Record(LedgerStatus.Delivered));
        _ledger.FindOldestPendingAsync("invoices", Arg.Any<CancellationToken>())
            .Returns((PipelineLedgerRecord?)null);

        var result = await _gate.EvaluateAsync(Envelope(), CancellationToken.None);

        result.Decision.ShouldBe(GateDecision.Release);
    }

    [Fact]
    public async Task MissingLedgerRecordDeadLetters()
    {
        _ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((PipelineLedgerRecord?)null);

        var result = await _gate.EvaluateAsync(Envelope(), CancellationToken.None);

        result.Decision.ShouldBe(GateDecision.DeadLetter);
        result.DeadLetterReason.ShouldBe("LedgerRecordMissing");
    }

    [Fact]
    public async Task TransientLedgerFailureAbandons()
    {
        _ledger.FindAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Throws(new RequestFailedException(503, "throttled"));

        var result = await _gate.EvaluateAsync(Envelope(), CancellationToken.None);

        result.Decision.ShouldBe(GateDecision.Abandon);
    }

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

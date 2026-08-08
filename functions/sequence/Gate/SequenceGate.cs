using Azure;
using Azure.Messaging.ServiceBus;
using Integration.Abstractions;
using Integration.Core.Ledger;

namespace Sequence.Gate;

public enum GateDecision
{
    /// <summary>This envelope's predecessors are all terminal — release it downstream.</summary>
    Release,

    /// <summary>An earlier record is still pending — hold (a delayed copy was scheduled).</summary>
    Hold,

    Abandon,
    DeadLetter,
}

public sealed record GateResult(
    GateDecision Decision,
    string? DeadLetterReason = null,
    string? DeadLetterDescription = null)
{
    public static readonly GateResult Release = new(GateDecision.Release);

    public static readonly GateResult Hold = new(GateDecision.Hold);

    public static readonly GateResult Abandon = new(GateDecision.Abandon);

    public static GateResult DeadLetter(string reason, string description) =>
        new(GateDecision.DeadLetter, reason, description);
}

/// <summary>The ordering gate between sequenced deliveries: an envelope may pass only when
/// it is the oldest non-terminal ledger record for its interface, i.e. every predecessor has
/// reached a terminal state. Holds are a broker-side scheduled copy — the source repo's
/// blocking <c>retryDelay()</c> sleep held the SB lock for the whole wait.</summary>
public sealed class SequenceGate(IPipelineLedger ledger)
{
    public async Task<GateResult> EvaluateAsync(PipelineEnvelope envelope, CancellationToken ct)
    {
        var source = envelope.Output ?? envelope.Source;
        var fileName = source.Path.Split('/')[^1];
        var ledgerId = LedgerIdFactory.CreateId(envelope.Publisher, envelope.InterfaceName, fileName);

        PipelineLedgerRecord? record;
        PipelineLedgerRecord? oldest;
        try
        {
            record = await ledger.FindAsync(ledgerId, LedgerIdFactory.PartitionKey(envelope.InterfaceName), ct);
            oldest = record is null ? null : await ledger.FindOldestPendingAsync(envelope.InterfaceName, ct);
        }
        catch (Exception ex) when (IsTransient(ex))
        {
            return GateResult.Abandon;
        }

        if (record is null)
        {
            return GateResult.DeadLetter(
                "LedgerRecordMissing", $"no ledger record '{ledgerId}' for this envelope");
        }

        // terminal record passing through again is a redelivery of already-released work
        if (record.Status is LedgerStatus.Delivered or LedgerStatus.Failed)
        {
            return GateResult.Release;
        }

        return oldest?.Id == record.Id ? GateResult.Release : GateResult.Hold;
    }

    private static bool IsTransient(Exception ex) => ex switch
    {
        RequestFailedException rfe => rfe.Status is 408 or 429 or >= 500,
        ServiceBusException sbe => sbe.IsTransient,
        IOException => true,
        TimeoutException => true,
        TaskCanceledException => true,
        _ => false,
    };
}

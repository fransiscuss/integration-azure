namespace Integration.Abstractions;

/// <summary>Status machine for a file/event moving through a pipeline, persisted in the
/// Cosmos ledger. Mirrors the source repo's states so operational tooling and dashboards
/// built against them keep working, minus the byte-for-byte id format.</summary>
public enum LedgerStatus
{
    Received,
    InProgress,
    Ready,
    DeliveryTriggered,
    DeliveryInProgress,
    Delivered,
    Failed,
}

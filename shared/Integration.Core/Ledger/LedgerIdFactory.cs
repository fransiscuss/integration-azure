namespace Integration.Core.Ledger;

/// <summary>Builds the Cosmos ledger id and partition key. Deliberately not compatible with
/// the source repo's <c>{subscriber}-{dir}${publisher}${file}</c> concatenation — this is a
/// greenfield implementation (see docs/MIGRATION-FROM-NODEJS.md) — but is documented here as
/// the single place the format is decided, instead of being reconstructed ad hoc per file as
/// in the source.</summary>
public static class LedgerIdFactory
{
    /// <summary>Partition key is the interface name, matching <c>connector.yaml</c>'s
    /// <c>cosmos.container.partitionKey: /interface</c> so every connector for the same
    /// interface reads and writes the same logical partition.</summary>
    public static string PartitionKey(string interfaceName) => interfaceName;

    public static string CreateId(string publisher, string interfaceName, string fileName) =>
        $"{publisher}:{interfaceName}:{fileName}";
}

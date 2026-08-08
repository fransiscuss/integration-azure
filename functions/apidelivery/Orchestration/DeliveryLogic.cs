namespace ApiDelivery.Orchestration;

/// <summary>Page math and status classification, kept pure so the orchestration's decisions
/// are unit-testable without a Durable Task backend.</summary>
public static class PageCalculator
{
    public static int PageCount(int recordCount, int pageSize) =>
        recordCount == 0 ? 0 : (int)Math.Ceiling(recordCount / (double)pageSize);

    public static (int Skip, int Take) Slice(int page, int pageSize) =>
        (page * pageSize, pageSize);
}

public static class StatusClassifier
{
    public static bool IsSuccess(int status, int[] successCodes) => successCodes.Contains(status);

    /// <summary>Terminal codes fail the delivery immediately; anything else non-success is
    /// left to the retry policy.</summary>
    public static bool IsTerminal(int status, int[] terminalCodes) => terminalCodes.Contains(status);
}

/// <summary>Deterministic singleton instance id — the source repo's idempotency pattern,
/// kept: re-POSTing the same file's delivery request attaches to the in-flight (or
/// completed) orchestration instead of starting a second delivery.</summary>
public static class InstanceIdFactory
{
    public static string Create(string publisher, string interfaceName, string fileName) =>
        $"apidelivery:{publisher}:{interfaceName}:{fileName}";
}

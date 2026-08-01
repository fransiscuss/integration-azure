namespace Subscription.Routing;

/// <summary>What the router decided. The Function maps this onto Service Bus settlement:
/// <see cref="Dispatched"/> lets the host complete the message, <see cref="Rejected"/> is
/// dead-lettered with the given reason. Transient failures never produce an outcome — they
/// throw and are abandoned by the caller.</summary>
public abstract record RoutingOutcome
{
    public sealed record Dispatched(string QueueName) : RoutingOutcome;

    public sealed record Rejected(string Reason, string Description) : RoutingOutcome;
}

internal static class DeadLetterReasons
{
    public const string InvalidEnvelope = "InvalidEnvelope";
    public const string UnparseableSubject = "UnparseableSubject";
    public const string UnknownSubscriber = "UnknownSubscriber";
    public const string NoRoute = "NoRoute";
    public const string RouteNotConfigured = "RouteNotConfigured";
}

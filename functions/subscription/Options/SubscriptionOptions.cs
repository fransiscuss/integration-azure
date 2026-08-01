namespace Subscription.Options;

/// <summary>The subscription router's config: the subject regex and the branch table.
/// Mounted from the layer-4 config blob under the <c>Subscription</c> section. See
/// config/subscription.sample.yaml for a worked example and README.md for the field
/// reference. Per-subscriber instance configs (<c>subscribers:</c>) stay in
/// <c>IConfiguration</c> — their shape is free-form, so they don't bind to a record.</summary>
public sealed record SubscriptionOptions
{
    /// <summary>Named-group regex applied to the blob-created event subject. Must capture
    /// <c>container</c>, <c>publisher</c>, <c>interface</c> and <c>file</c>; any other named
    /// group becomes a <c>FileNameTokens</c> entry on the outbound envelope.</summary>
    public required string SubjectPattern { get; init; }

    /// <summary>Ordered branch table. First entry whose <c>when</c> matches wins; an entry
    /// with no <c>when</c> is the <c>otherwise</c> fallback and must come last.</summary>
    public required IReadOnlyList<RouteConfig> Routes { get; init; }
}

public sealed record RouteConfig
{
    /// <summary>Tiny predicate grammar: <c>path != null</c>, <c>path == null</c> or
    /// <c>path == 'literal'</c>, evaluated against the subscriber's instance config merged
    /// with the subject's named groups. <see langword="null"/> means <c>otherwise</c>.</summary>
    public string? When { get; init; }

    /// <summary>App setting <em>name</em> — the actual queue name is resolved from
    /// <c>IConfiguration</c> at dispatch time, so queue topology stays a deployment concern.</summary>
    public required string Then { get; init; }
}

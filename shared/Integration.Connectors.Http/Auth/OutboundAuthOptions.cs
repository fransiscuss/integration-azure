namespace Integration.Connectors.Http.Auth;

public enum OutboundAuthMode
{
    None,
    ApiKey,
    Hmac,
    AadClientCredentials,
}

/// <summary>Configures how <see cref="IRequestAuthenticator"/> signs an outbound request.
/// One shape covers <c>apidelivery</c> and <c>webhookdelivery</c> — the source repo hard-codes
/// AAD-only for the JDE call and a bare webhook URL for Teams; here it is one config surface.</summary>
public sealed record OutboundAuthOptions
{
    public OutboundAuthMode Mode { get; init; } = OutboundAuthMode.None;

    public string? ApiKeyHeaderName { get; init; }

    public string? ApiKeyValue { get; init; }

    public string? HmacHeaderName { get; init; }

    public string? HmacSecret { get; init; }

    public string? TokenScope { get; init; }
}

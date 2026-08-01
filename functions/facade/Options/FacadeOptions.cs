using System.Text.Json.Nodes;

namespace Facade.Options;

/// <summary>The whole facade config: every configured endpoint, in one document. See
/// config/facade.sample.yaml for a worked example and README.md for the field reference.</summary>
public sealed record FacadeOptions
{
    public string BasePath { get; init; } = string.Empty;

    public RouteDefaults Defaults { get; init; } = new();

    public required IReadOnlyList<RouteConfig> Routes { get; init; }
}

public sealed record RouteDefaults
{
    public int MaxBodyBytes { get; init; } = 1_048_576;

    public string? RequireContentType { get; init; } = "application/json";

    public IdempotencyOptions? Idempotency { get; init; }
}

public sealed record IdempotencyOptions
{
    public string Header { get; init; } = "Idempotency-Key";

    public TimeSpan Ttl { get; init; } = TimeSpan.FromHours(24);
}

public sealed record RouteConfig
{
    public required string Id { get; init; }

    public required string Route { get; init; }

    public IReadOnlyList<string> Methods { get; init; } = ["POST"];

    public AuthConfig Auth { get; init; } = new();

    public ValidationConfig? Validation { get; init; }

    public required CloudEventMapping CloudEvent { get; init; }

    public IReadOnlyList<SinkConfig> Sinks { get; init; } = [];

    /// <summary><c>fail</c>: the whole request fails if any sink publish fails.
    /// <c>accept</c>: the request still succeeds if at least one sink accepted the event.</summary>
    public string OnPartialFailure { get; init; } = "fail";

    public ResponseConfig Response { get; init; } = new();

    public int? MaxBodyBytes { get; init; }

    public string? RequireContentType { get; init; }
}

public enum AuthMode
{
    None,
    FunctionKey,
    AadJwt,
    ApiKey,
    Hmac,
}

public sealed record AuthConfig
{
    public AuthMode Mode { get; init; } = AuthMode.None;

    public string? Issuer { get; init; }

    public string? Audience { get; init; }

    public IReadOnlyList<string> RequiredScopes { get; init; } = [];

    /// <summary>App setting name (already Key Vault-resolved) holding the expected secret
    /// for <see cref="AuthMode.FunctionKey"/>, <see cref="AuthMode.ApiKey"/> or
    /// <see cref="AuthMode.Hmac"/>.</summary>
    public string? SecretSettingName { get; init; }

    public string HeaderName { get; init; } = "x-api-key";
}

public sealed record ValidationConfig
{
    public required string SchemaRef { get; init; }

    public bool RejectUnknownProperties { get; init; }
}

public sealed record CloudEventMapping
{
    /// <summary><c>structured</c>: the whole CloudEvent becomes the message body.
    /// <c>binary</c>: the payload is the body and attributes ride as broker headers.</summary>
    public string Binding { get; init; } = "structured";

    public string SpecVersion { get; init; } = "1.0";

    public required string Type { get; init; }

    public required string Source { get; init; }

    public required string Id { get; init; }

    public string? Subject { get; init; }

    public string? Time { get; init; }

    public string DataContentType { get; init; } = "application/json";

    public string? DataSchema { get; init; }

    public IReadOnlyDictionary<string, string> Extensions { get; init; } = new Dictionary<string, string>();

    public string Data { get; init; } = "${$}";
}

public abstract record SinkConfig
{
    public required string Kind { get; init; }
}

public sealed record EventGridSinkConfig : SinkConfig
{
    public required string Endpoint { get; init; }
}

public sealed record ServiceBusSinkConfig : SinkConfig
{
    /// <summary>Queue name for <c>kind: servicebus-queue</c>, topic name for
    /// <c>kind: servicebus-topic</c>.</summary>
    public required string QueueOrTopic { get; init; }

    public string? MessageId { get; init; }

    public string? SessionId { get; init; }

    public IReadOnlyDictionary<string, string> ApplicationProperties { get; init; } = new Dictionary<string, string>();
}

public sealed record ResponseConfig
{
    public ResponseCase OnSuccess { get; init; } = new() { Status = 202 };

    public ResponseCase OnValidationError { get; init; } = new() { Status = 400, ProblemDetails = true };

    public ResponseCase OnAuthError { get; init; } = new() { Status = 401, ProblemDetails = true };

    public ResponseCase OnIdempotentReplay { get; init; } = new() { Status = 200 };

    public ResponseCase OnSinkError { get; init; } = new() { Status = 503, ProblemDetails = true };
}

public sealed record ResponseCase
{
    public int Status { get; init; } = 200;

    public IReadOnlyDictionary<string, string> Headers { get; init; } = new Dictionary<string, string>();

    public JsonNode? Body { get; init; }

    public bool ProblemDetails { get; init; }
}

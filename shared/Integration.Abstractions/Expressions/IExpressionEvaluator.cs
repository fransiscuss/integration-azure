using System.Text.Json.Nodes;

namespace Integration.Abstractions.Expressions;

/// <summary>Evaluates the small, non-Turing-complete expression language used across the
/// facade's CloudEvent mapping, sink projection and response templates, and reused by
/// <c>subscription</c> for filename-token substitution. See docs/FACADE.md for the grammar.</summary>
public interface IExpressionEvaluator
{
    /// <summary>Evaluates a single expression (e.g. <c>$.customer.id</c> or
    /// <c>$header['x-id'] ?? $newGuid</c>) and returns the typed result — numbers, booleans
    /// and objects keep their JSON type rather than being stringified.</summary>
    public JsonNode? Evaluate(string expression, ExpressionContext context);

    /// <summary>Evaluates a template containing zero or more <c>${...}</c> interpolations
    /// embedded in literal text (e.g. <c>"orders/${$.customer.id}"</c>) and returns a string.</summary>
    public string EvaluateTemplate(string templateText, ExpressionContext context);

    /// <summary>When <paramref name="raw"/> is exactly one <c>${...}</c> interpolation with
    /// no surrounding text, returns the typed value (number/bool/object survive); otherwise
    /// falls back to string interpolation. Used for config values where <c>"${$.count}"</c>
    /// should stay a number rather than becoming the string <c>"3"</c>.</summary>
    public JsonNode? EvaluateAsNode(string raw, ExpressionContext context);
}

/// <summary>Everything an expression may reference. <see cref="Config"/> is a flattened
/// key/value view of the connector's own resolved configuration, exposed as
/// <c>$config.x</c>.</summary>
public sealed record ExpressionContext
{
    public JsonNode? Body { get; init; }

    public IReadOnlyDictionary<string, string> Headers { get; init; } = new Dictionary<string, string>();

    public IReadOnlyDictionary<string, string> Query { get; init; } = new Dictionary<string, string>();

    public IReadOnlyDictionary<string, string> Route { get; init; } = new Dictionary<string, string>();

    public IReadOnlyDictionary<string, string> Config { get; init; } = new Dictionary<string, string>();

    public JsonNode? MappedCloudEvent { get; init; }

    public required string TraceId { get; init; }

    public required string RequestId { get; init; }

    public required DateTimeOffset Now { get; init; }

    public Func<Guid> NewGuid { get; init; } = Guid.NewGuid;
}

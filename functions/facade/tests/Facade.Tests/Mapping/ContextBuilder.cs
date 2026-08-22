using System.Text.Json.Nodes;
using Integration.Abstractions.Expressions;

namespace Facade.Tests.Mapping;

internal static class ContextBuilder
{
    public static ExpressionContext ForBody(JsonNode? body, DateTimeOffset? now = null) => new()
    {
        Body = body,
        Headers = new Dictionary<string, string>(),
        Query = new Dictionary<string, string>(),
        Route = new Dictionary<string, string>(),
        Config = new Dictionary<string, string>(),
        TraceId = "trace-123",
        RequestId = "request-456",
        Now = now ?? DateTimeOffset.Parse("2026-08-22T11:00:00Z"),
        NewGuid = () => Guid.Parse("11111111-1111-1111-1111-111111111111"),
    };

    public static ExpressionContext WithHeaders(this ExpressionContext ctx, Dictionary<string, string> headers) =>
        ctx with { Headers = headers };

    public static ExpressionContext WithRoute(this ExpressionContext ctx, Dictionary<string, string> route) =>
        ctx with { Route = route };
}

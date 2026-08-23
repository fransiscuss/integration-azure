using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Facade.Auth;
using Facade.Idempotency;
using Facade.Mapping;
using Facade.Options;
using Facade.Responses;
using Facade.Routing;
using Facade.Sinks;
using Facade.Validation;
using Integration.Abstractions.Expressions;
using Integration.Core.Telemetry;
using Microsoft.AspNetCore.Http;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Options;

namespace Facade.Functions;

/// <summary>The single HTTP trigger behind every configured facade endpoint. Route
/// matching, auth, validation, mapping, sinks and response are all driven by the
/// <see cref="RouteConfig"/> the path matched — adding an endpoint is a config change here,
/// never a new function. See docs/FACADE.md.</summary>
public sealed class FacadeFunction(
    RouteMatcher routeMatcher,
    IOptionsMonitor<FacadeOptions> options,
    RouteAuthenticator authenticator,
    SchemaRegistry schemaRegistry,
    CloudEventMapper mapper,
    FacadeSinkPublisher sinkPublisher,
    IdempotencyStore idempotencyStore,
    IExpressionEvaluator evaluator,
    ConnectorTelemetry telemetry)
{
    [Function("FacadeApi")]
    public async Task<IResult> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", "post", "put", "patch", "delete", Route = "{*path}")]
        HttpRequest request,
        CancellationToken ct)
    {
        using var activity = telemetry.ActivitySource.StartActivity("facade.request");

        var path = request.Path.Value ?? "/";
        var match = routeMatcher.Match(request.Method, path);
        if (match is null)
        {
            telemetry.MessagesRequeued.Add(0); // no-op: keeps the counter registered for dashboards even on 404s
            return Results.NotFound();
        }

        var route = match.Route;
        var defaults = options.CurrentValue.Defaults;
        activity?.SetTag("facade.route_id", route.Id);

        var maxBodyBytes = route.MaxBodyBytes ?? defaults.MaxBodyBytes;
        if (request.ContentLength is { } contentLength && contentLength > maxBodyBytes)
        {
            return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        var requiredContentType = route.RequireContentType ?? defaults.RequireContentType;
        if (requiredContentType is not null && request.ContentType?.StartsWith(requiredContentType, StringComparison.OrdinalIgnoreCase) != true)
        {
            return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
        }

        using var reader = new StreamReader(request.Body, Encoding.UTF8);
        var bodyText = await reader.ReadToEndAsync(ct);
        var bodyBytes = Encoding.UTF8.GetBytes(bodyText);
        if (bodyBytes.Length > maxBodyBytes)
        {
            return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        var headers = request.Headers.ToDictionary(h => h.Key.ToLowerInvariant(), h => h.Value.ToString());
        var query = request.Query.ToDictionary(q => q.Key, q => q.Value.ToString());

        var authResult = await authenticator.AuthenticateAsync(route.Auth, headers, bodyBytes, ct);
        if (!authResult.Success)
        {
            var authContext = BuildContext(null, headers, query, match.RouteValues);
            return ResponseBuilder.Build(request, route.Response.OnAuthError, authContext, evaluator, authResult.FailureReason);
        }

        JsonNode? bodyJson;
        try
        {
            bodyJson = string.IsNullOrWhiteSpace(bodyText) ? null : JsonNode.Parse(bodyText);
        }
        catch (JsonException)
        {
            var invalidJsonContext = BuildContext(null, headers, query, match.RouteValues);
            return ResponseBuilder.Build(request, route.Response.OnValidationError, invalidJsonContext, evaluator, "request body is not valid JSON");
        }

        var context = BuildContext(bodyJson, headers, query, match.RouteValues);

        if (route.Validation is not null)
        {
            var errors = await schemaRegistry.ValidateAsync(route.Validation.SchemaRef, bodyJson, ct);
            if (errors.Count > 0)
            {
                return ResponseBuilder.Build(request, route.Response.OnValidationError, context, evaluator, string.Join("; ", errors));
            }
        }

        if (defaults.Idempotency is { } idempotency &&
            headers.TryGetValue(idempotency.Header.ToLowerInvariant(), out var idempotencyKey) &&
            !string.IsNullOrEmpty(idempotencyKey))
        {
            var isFirstSeen = await idempotencyStore.TryRecordAsync(route.Id, idempotencyKey, idempotency.Ttl, ct);
            if (!isFirstSeen)
            {
                var replayMapped = mapper.Map(route.CloudEvent, context);
                return ResponseBuilder.Build(request, route.Response.OnIdempotentReplay, WithMappedEvent(context, replayMapped), evaluator);
            }
        }

        MappedCloudEvent mapped;
        try
        {
            mapped = mapper.Map(route.CloudEvent, context);
        }
        catch (FacadeMappingException ex)
        {
            return ResponseBuilder.Build(request, route.Response.OnValidationError, context, evaluator, ex.Message);
        }

        var mappedContext = WithMappedEvent(context, mapped);

        var sinkResults = new List<SinkPublishResult>();
        foreach (var sink in route.Sinks)
        {
            sinkResults.Add(await sinkPublisher.PublishAsync(sink, mapped, route.CloudEvent.Binding, mappedContext, ct));
        }

        var failures = sinkResults.Where(r => !r.Success).ToList();
        if (failures.Count > 0 && (route.OnPartialFailure == "fail" || failures.Count == sinkResults.Count))
        {
            telemetry.MessagesDeadLettered.Add(1);
            return ResponseBuilder.Build(request, route.Response.OnSinkError, mappedContext, evaluator, string.Join("; ", failures.Select(f => f.Error)));
        }

        telemetry.MessagesProcessed.Add(1);
        return ResponseBuilder.Build(request, route.Response.OnSuccess, mappedContext, evaluator);
    }

    private static ExpressionContext BuildContext(
        JsonNode? body,
        IReadOnlyDictionary<string, string> headers,
        IReadOnlyDictionary<string, string> query,
        IReadOnlyDictionary<string, string> routeValues) => new()
        {
            Body = body,
            Headers = headers,
            Query = query,
            Route = routeValues,
            Config = new Dictionary<string, string>(),
            TraceId = Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString(),
            RequestId = Guid.NewGuid().ToString(),
            Now = DateTimeOffset.UtcNow,
        };

    private static ExpressionContext WithMappedEvent(ExpressionContext context, MappedCloudEvent mapped) =>
        context with { MappedCloudEvent = mapped.Envelope };
}

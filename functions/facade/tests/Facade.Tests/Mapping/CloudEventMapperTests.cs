using System.Text.Json;
using System.Text.Json.Nodes;
using Facade.Mapping;
using Facade.Options;
using Integration.Core.Expressions;
using Shouldly;
using Xunit;
using static VerifyXunit.Verifier;

namespace Facade.Tests.Mapping;

public sealed class CloudEventMapperTests
{
    private static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true };
    private readonly CloudEventMapper _mapper = new(new ExpressionEvaluator());

    [Fact]
    public Task MapsStructuredCloudEvent()
    {
        var body = JsonNode.Parse("""{"orderId":"ORD-1","customer":{"id":"C-1","tenantId":"T-1"},"occurredAt":"2026-08-22T10:00:00Z"}""")!;
        var context = ContextBuilder.ForBody(body)
            .WithHeaders(new() { ["x-correlation-id"] = "corr-789" })
            .WithRoute(new() { ["orgId"] = "acme" });

        var mapping = new CloudEventMapping
        {
            Binding = "structured",
            Type = "com.acme.order.created.v1",
            Source = "/acme/orders/${$route['orgId']}",
            Id = "${$.orderId}",
            Subject = "orders/${$.customer.id}",
            Time = "${$.occurredAt}",
            DataContentType = "application/json",
            Extensions = new Dictionary<string, string>
            {
                ["correlationid"] = "${$header['x-correlation-id'] ?? $traceId}",
                ["tenantid"] = "${$.customer.tenantId}",
                ["partitionkey"] = "${$.customer.id | hash:sha256 | substr:0,16}",
                ["ingestedby"] = "facade",
            },
            Data = "${$}",
        };

        var mapped = _mapper.Map(mapping, context);
        return Verify(mapped.Envelope.ToJsonString(IndentedJson));
    }

    [Fact]
    public Task MapsBinaryCloudEvent()
    {
        var body = JsonNode.Parse("""{"orderId":"ORD-2"}""")!;
        var context = ContextBuilder.ForBody(body);

        var mapping = new CloudEventMapping
        {
            Binding = "binary",
            Type = "com.acme.order.created.v1",
            Source = "/acme/orders",
            Id = "${$.orderId}",
            Data = "${$}",
        };

        var mapped = _mapper.Map(mapping, context);
        return Verify(new
        {
            Attributes = mapped.Attributes,
            Data = mapped.Data?.ToJsonString(),
        });
    }

    [Fact]
    public Task DefaultsTimeWhenNotProvided()
    {
        var body = JsonNode.Parse("""{"orderId":"ORD-3"}""")!;
        var context = ContextBuilder.ForBody(body);

        var mapping = new CloudEventMapping
        {
            Type = "com.acme.order.created.v1",
            Source = "/acme/orders",
            Id = "${$.orderId}",
            Data = "${$}",
        };

        var mapped = _mapper.Map(mapping, context);
        return Verify(mapped.Envelope.ToJsonString(IndentedJson));
    }

    [Fact]
    public void MissingRequiredIdThrows()
    {
        var body = JsonNode.Parse("""{}""");
        var context = ContextBuilder.ForBody(body);

        var mapping = new CloudEventMapping
        {
            Type = "com.acme.order.created.v1",
            Source = "/acme/orders",
            Id = "${$.missing}",
            Data = "${$}",
        };

        Should.Throw<FacadeMappingException>(() => _mapper.Map(mapping, context));
    }
}

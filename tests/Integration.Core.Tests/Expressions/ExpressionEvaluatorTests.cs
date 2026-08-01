using System.Text.Json.Nodes;
using Integration.Abstractions.Expressions;
using Integration.Core.Expressions;
using Shouldly;
using Xunit;

namespace Integration.Core.Tests.Expressions;

public class ExpressionEvaluatorTests
{
    private readonly ExpressionEvaluator _sut = new();

    private static ExpressionContext ContextWithBody(string json, IReadOnlyDictionary<string, string>? headers = null) => new()
    {
        Body = JsonNode.Parse(json),
        Headers = headers ?? new Dictionary<string, string>(),
        TraceId = "trace-1",
        RequestId = "req-1",
        Now = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
        NewGuid = () => Guid.Parse("00000000-0000-0000-0000-000000000001"),
    };

    [Fact]
    public void Evaluates_json_path_into_body()
    {
        var context = ContextWithBody("""{"customer":{"id":"C-9"}}""");
        var result = _sut.Evaluate("$.customer.id", context);
        result!.GetValue<string>().ShouldBe("C-9");
    }

    [Fact]
    public void Falls_back_through_coalesce_chain_to_literal()
    {
        var context = ContextWithBody("{}");
        var result = _sut.Evaluate("$.missing ?? $header['x-id'] ?? 'fallback'", context);
        result!.GetValue<string>().ShouldBe("fallback");
    }

    [Fact]
    public void Reads_header_case_sensitively_by_key()
    {
        var context = ContextWithBody("{}", new Dictionary<string, string> { ["x-correlation-id"] = "abc-123" });
        var result = _sut.Evaluate("$header['x-correlation-id']", context);
        result!.GetValue<string>().ShouldBe("abc-123");
    }

    [Fact]
    public void Applies_upper_pipe()
    {
        var context = ContextWithBody("""{"name":"acme"}""");
        var result = _sut.Evaluate("$.name | upper", context);
        result!.GetValue<string>().ShouldBe("ACME");
    }

    [Fact]
    public void Applies_hash_pipe()
    {
        var context = ContextWithBody("""{"id":"abc"}""");
        var result = _sut.Evaluate("$.id | hash:sha256", context);
        result!.GetValue<string>().ShouldBe(Convert.ToHexStringLower(
            System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("abc"))));
    }

    [Fact]
    public void Default_pipe_only_applies_when_value_missing()
    {
        var context = ContextWithBody("{}");
        var result = _sut.Evaluate("$.missing | default:'0'", context);
        result!.GetValue<string>().ShouldBe("0");
    }

    [Fact]
    public void Whole_body_reference_returns_entire_document()
    {
        var context = ContextWithBody("""{"a":1}""");
        var result = _sut.Evaluate("$", context);
        result!.ToJsonString().ShouldBe("""{"a":1}""");
    }

    [Fact]
    public void Ambient_values_resolve()
    {
        var context = ContextWithBody("{}");
        _sut.Evaluate("$now", context)!.GetValue<string>().ShouldBe("2026-01-01T00:00:00.0000000+00:00");
        _sut.Evaluate("$newGuid", context)!.GetValue<string>().ShouldBe("00000000-0000-0000-0000-000000000001");
        _sut.Evaluate("$traceId", context)!.GetValue<string>().ShouldBe("trace-1");
    }

    [Fact]
    public void Unrecognised_token_throws_naming_the_expression()
    {
        var context = ContextWithBody("{}");
        var ex = Should.Throw<ExpressionEvaluationException>(() => _sut.Evaluate("$bogus", context));
        ex.Expression.ShouldBe("$bogus");
    }

    [Fact]
    public void EvaluateTemplate_interpolates_within_literal_text()
    {
        var context = ContextWithBody("""{"customer":{"id":"C-9"}}""");
        var result = _sut.EvaluateTemplate("orders/${$.customer.id}/created", context);
        result.ShouldBe("orders/C-9/created");
    }

    [Fact]
    public void EvaluateAsNode_preserves_type_for_whole_expression()
    {
        var context = ContextWithBody("""{"count":3}""");
        var result = _sut.EvaluateAsNode("${$.count}", context);
        result!.GetValue<double>().ShouldBe(3);
    }

    [Fact]
    public void EvaluateAsNode_stringifies_mixed_template()
    {
        var context = ContextWithBody("""{"count":3}""");
        var result = _sut.EvaluateAsNode("count is ${$.count}", context);
        result!.GetValue<string>().ShouldBe("count is 3");
    }
}

using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Integration.Abstractions.Expressions;
using Json.Path;

namespace Integration.Core.Expressions;

/// <summary>The mini expression language behind the facade's CloudEvent mapping, sink
/// projection, response templates, and <c>subscription</c>'s filename-token substitution.
/// Deliberately not Turing-complete: no user code ever executes, only JSONPath lookups,
/// a fixed set of ambient values, null-coalescing fallback, and a fixed pipe vocabulary.
/// See docs/FACADE.md for the grammar table.</summary>
public sealed partial class ExpressionEvaluator : IExpressionEvaluator
{
    private static readonly ConcurrentDictionary<string, IReadOnlyList<Alternative>> Cache = new();

    public JsonNode? Evaluate(string expression, ExpressionContext context)
    {
        var alternatives = Cache.GetOrAdd(expression, Parse);
        foreach (var alt in alternatives)
        {
            var value = ResolveBase(alt.Base, expression, context);
            foreach (var pipe in alt.Pipes)
            {
                value = ApplyPipe(pipe, value, expression, context);
            }

            if (!IsNullOrEmpty(value))
            {
                return value;
            }
        }

        return null;
    }

    public string EvaluateTemplate(string templateText, ExpressionContext context)
    {
        return InterpolationPattern().Replace(templateText, m =>
        {
            var value = Evaluate(m.Groups[1].Value, context);
            return ToTemplateString(value);
        });
    }

    /// <summary>When <paramref name="raw"/> is exactly one <c>${...}</c> interpolation with
    /// no surrounding text, returns the typed value (number/bool/object survive); otherwise
    /// falls back to string interpolation. Used by config binders for CloudEvent attribute
    /// and sink-property values, where <c>"${$.count}"</c> should stay a number.</summary>
    public JsonNode? EvaluateAsNode(string raw, ExpressionContext context)
    {
        var m = WholeInterpolationPattern().Match(raw);
        return m.Success ? Evaluate(m.Groups[1].Value, context) : JsonValue.Create(EvaluateTemplate(raw, context));
    }

    private static JsonNode? ResolveBase(string token, string originalExpression, ExpressionContext context)
    {
        if (token.Length >= 2 && token[0] == '\'' && token[^1] == '\'')
        {
            return JsonValue.Create(token[1..^1]);
        }

        if (token is "true" or "false")
        {
            return JsonValue.Create(bool.Parse(token));
        }

        if (double.TryParse(token, out var number))
        {
            return JsonValue.Create(number);
        }

        if (token == "$")
        {
            return context.Body?.DeepClone();
        }

        if (token.StartsWith("$.", StringComparison.Ordinal))
        {
            return EvaluateJsonPath(token, context.Body);
        }

        if (token.StartsWith("$ce.", StringComparison.Ordinal) || token == "$ce")
        {
            var path = token == "$ce" ? "$" : "$" + token["$ce".Length..];
            return EvaluateJsonPath(path, context.MappedCloudEvent);
        }

        switch (token)
        {
            case "$now":
                return JsonValue.Create(context.Now.ToString("O"));
            case "$newGuid":
                return JsonValue.Create(context.NewGuid().ToString());
            case "$traceId":
                return JsonValue.Create(context.TraceId);
            case "$requestId":
                return JsonValue.Create(context.RequestId);
        }

        var bracketMatch = BracketLookupPattern().Match(token);
        if (bracketMatch.Success)
        {
            var source = bracketMatch.Groups["source"].Value;
            var key = bracketMatch.Groups["key"].Value;
            return source switch
            {
                "header" => Lookup(context.Headers, key),
                "query" => Lookup(context.Query, key),
                "route" => Lookup(context.Route, key),
                "env" => JsonValue.Create(Environment.GetEnvironmentVariable(key)),
                _ => throw new ExpressionEvaluationException(originalExpression, $"unknown source '{source}'"),
            };
        }

        var configMatch = ConfigLookupPattern().Match(token);
        if (configMatch.Success)
        {
            var key = configMatch.Groups[1].Value.Replace('.', ':');
            return Lookup(context.Config, key);
        }

        throw new ExpressionEvaluationException(originalExpression, $"unrecognised token '{token}'");
    }

    private static JsonValue? Lookup(IReadOnlyDictionary<string, string> map, string key) =>
        map.TryGetValue(key, out var value) ? JsonValue.Create(value) : null;

    private static JsonNode? EvaluateJsonPath(string path, JsonNode? body)
    {
        if (body is null)
        {
            return null;
        }

        var parsed = JsonPath.Parse(path);
        var result = parsed.Evaluate(body);
        return result.Matches.Count > 0 ? result.Matches[0].Value?.DeepClone() : null;
    }

    private static JsonNode? ApplyPipe(string pipe, JsonNode? value, string originalExpression, ExpressionContext context)
    {
        var split = pipe.IndexOf(':');
        var name = split < 0 ? pipe : pipe[..split];
        var args = split < 0 ? string.Empty : pipe[(split + 1)..];

        return name switch
        {
            "upper" => JsonValue.Create(AsString(value)?.ToUpperInvariant()),
            "lower" => JsonValue.Create(AsString(value)?.ToLowerInvariant()),
            "trim" => JsonValue.Create(AsString(value)?.Trim()),
            "json" => JsonValue.Create(value?.ToJsonString() ?? "null"),
            "iso8601" => JsonValue.Create(DateTimeOffset.Parse(AsString(value) ?? string.Empty).ToString("O")),
            "hash" => JsonValue.Create(Hash(args, AsString(value) ?? string.Empty)),
            "substr" => JsonValue.Create(Substr(args, AsString(value) ?? string.Empty)),
            "default" => IsNullOrEmpty(value) ? ResolveBase(args, originalExpression, context) : value,
            _ => throw new ExpressionEvaluationException(originalExpression, $"unknown pipe '{name}'"),
        };
    }

    private static string Hash(string algorithm, string input)
    {
        var bytes = Encoding.UTF8.GetBytes(input);
        var digest = algorithm switch
        {
            "sha256" => SHA256.HashData(bytes),
            _ => throw new NotSupportedException($"unsupported hash algorithm '{algorithm}'"),
        };
        return Convert.ToHexStringLower(digest);
    }

    private static string Substr(string args, string input)
    {
        var parts = args.Split(',');
        var start = int.Parse(parts[0]);
        var length = parts.Length > 1 ? int.Parse(parts[1]) : input.Length - start;
        start = Math.Clamp(start, 0, input.Length);
        length = Math.Clamp(length, 0, input.Length - start);
        return input.Substring(start, length);
    }

    private static string? AsString(JsonNode? node) =>
        node is JsonValue v && v.TryGetValue<string>(out var s) ? s : node?.ToJsonString();

    private static string ToTemplateString(JsonNode? node) => node switch
    {
        null => string.Empty,
        JsonValue v when v.TryGetValue<string>(out var s) => s,
        _ => node.ToJsonString(),
    };

    private static bool IsNullOrEmpty(JsonNode? node) =>
        node is null || (node is JsonValue v && v.TryGetValue<string>(out var s) && string.IsNullOrEmpty(s));

    private static IReadOnlyList<Alternative> Parse(string expression)
    {
        var alternatives = new List<Alternative>();
        foreach (var alt in SplitTopLevel(expression, "??"))
        {
            var segments = SplitTopLevel(alt.Trim(), "|").Select(s => s.Trim()).ToList();
            alternatives.Add(new Alternative(segments[0], segments.Skip(1).ToList()));
        }

        return alternatives;
    }

    private static List<string> SplitTopLevel(string input, string separator)
    {
        var parts = new List<string>();
        var depth = 0;
        var inQuote = false;
        var start = 0;
        var i = 0;
        while (i < input.Length)
        {
            var c = input[i];
            if (c == '\'')
            {
                inQuote = !inQuote;
            }
            else if (!inQuote && (c == '[' || c == '('))
            {
                depth++;
            }
            else if (!inQuote && (c == ']' || c == ')'))
            {
                depth--;
            }
            else if (!inQuote && depth == 0 && input.AsSpan(i).StartsWith(separator, StringComparison.Ordinal))
            {
                parts.Add(input[start..i]);
                i += separator.Length;
                start = i;
                continue;
            }

            i++;
        }

        parts.Add(input[start..]);
        return parts;
    }

    [GeneratedRegex(@"\$\{(.+?)\}")]
    private static partial Regex InterpolationPattern();

    [GeneratedRegex(@"^\$\{(.+)\}$")]
    private static partial Regex WholeInterpolationPattern();

    [GeneratedRegex(@"^\$(?<source>header|query|route|env)\['(?<key>[^']+)'\]$")]
    private static partial Regex BracketLookupPattern();

    [GeneratedRegex(@"^\$config\.(.+)$")]
    private static partial Regex ConfigLookupPattern();

    private readonly record struct Alternative(string Base, IReadOnlyList<string> Pipes);
}

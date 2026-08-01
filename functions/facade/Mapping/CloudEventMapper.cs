using System.Text.Json.Nodes;
using Facade.Options;
using Integration.Abstractions.Expressions;

namespace Facade.Mapping;

/// <summary>Builds a CloudEvent from a <see cref="CloudEventMapping"/> config entry and the
/// current request, using the shared expression evaluator for every attribute. This is the
/// literal implementation of "map CloudEvent header properties against the input payload"
/// from the plan: each CE attribute and extension is an expression over the request body,
/// headers, route values or ambient values.</summary>
public sealed class CloudEventMapper(IExpressionEvaluator evaluator)
{
    private static readonly HashSet<string> StandardAttributes =
        ["specversion", "id", "type", "source", "subject", "time", "datacontenttype", "dataschema"];

    public MappedCloudEvent Map(CloudEventMapping mapping, ExpressionContext context)
    {
        var id = RequireString("id", mapping.Id, context);
        var type = evaluator.EvaluateTemplate(mapping.Type, context);
        var source = evaluator.EvaluateTemplate(mapping.Source, context);

        var attributes = new Dictionary<string, string>
        {
            ["specversion"] = mapping.SpecVersion,
            ["id"] = id,
            ["type"] = type,
            ["source"] = source,
            ["datacontenttype"] = mapping.DataContentType,
        };

        if (mapping.Subject is not null)
        {
            attributes["subject"] = evaluator.EvaluateTemplate(mapping.Subject, context);
        }

        attributes["time"] = mapping.Time is not null
            ? evaluator.EvaluateTemplate(mapping.Time, context)
            : context.Now.ToString("O");

        if (mapping.DataSchema is not null)
        {
            attributes["dataschema"] = evaluator.EvaluateTemplate(mapping.DataSchema, context);
        }

        foreach (var (key, expression) in mapping.Extensions)
        {
            var value = evaluator.EvaluateAsNode(expression, context);
            var stringValue = value switch
            {
                null => null,
                JsonValue v when v.TryGetValue<string>(out var s) => s,
                _ => value.ToJsonString(),
            };

            if (stringValue is not null)
            {
                attributes[key] = stringValue;
            }
        }

        var data = evaluator.EvaluateAsNode(mapping.Data, context);

        var envelope = new JsonObject();
        foreach (var (key, value) in attributes)
        {
            envelope[key] = value;
        }

        envelope["data"] = data?.DeepClone();

        return new MappedCloudEvent(envelope, attributes, data);
    }

    /// <summary>Extension attributes only (excludes the seven standard CE attributes) — what
    /// gets projected onto broker headers in <c>binary</c> binding mode.</summary>
    public static IEnumerable<KeyValuePair<string, string>> ExtensionsOnly(MappedCloudEvent mapped) =>
        mapped.Attributes.Where(kv => !StandardAttributes.Contains(kv.Key));

    private string RequireString(string attributeName, string expression, ExpressionContext context)
    {
        var node = evaluator.EvaluateAsNode(expression, context);
        var value = node is JsonValue v && v.TryGetValue<string>(out var s) ? s : node?.ToString();
        if (string.IsNullOrEmpty(value))
        {
            throw new FacadeMappingException(attributeName, expression);
        }

        return value;
    }
}

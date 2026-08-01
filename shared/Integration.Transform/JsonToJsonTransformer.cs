using System.Text.Json;
using System.Text.Json.Nodes;
using Integration.Abstractions.Expressions;

namespace Integration.Transform;

/// <summary>Projects a JSON array of records into a new shape using the same expression
/// language as the facade's CloudEvent mapping (<c>Integration.Core.Expressions</c>). The
/// mapping is a flat <c>outputField: expression</c> table read from
/// <see cref="TransformContext.Properties"/> under the <c>map.</c> prefix, e.g.
/// <c>map.customerId = $.custId</c>, <c>map.total = $.amount | default:'0'</c>.</summary>
public sealed class JsonToJsonTransformer(IExpressionEvaluator evaluator) : ITransformer
{
    private const string MapPrefix = "map.";

    public string Name => "JsonToJson";

    public async Task TransformAsync(Stream input, Stream output, TransformContext context, CancellationToken ct)
    {
        var mapping = context.Properties
            .Where(p => p.Key.StartsWith(MapPrefix, StringComparison.Ordinal))
            .ToDictionary(p => p.Key[MapPrefix.Length..], p => p.Value);

        var root = await JsonNode.ParseAsync(input, cancellationToken: ct)
            ?? throw new InvalidDataException("json input is empty");
        var records = root is JsonArray array ? array : [root];

        await using var writer = new Utf8JsonWriter(output);
        writer.WriteStartArray();

        foreach (var record in records)
        {
            var recordContext = new ExpressionContext
            {
                Body = record,
                Config = context.Properties,
                TraceId = string.Empty,
                RequestId = string.Empty,
                Now = DateTimeOffset.UtcNow,
            };

            writer.WriteStartObject();
            foreach (var (field, expression) in mapping)
            {
                var value = evaluator.Evaluate(expression, recordContext);
                writer.WritePropertyName(field);
                if (value is null)
                {
                    writer.WriteNullValue();
                }
                else
                {
                    value.WriteTo(writer);
                }
            }

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        await writer.FlushAsync(ct);
    }
}

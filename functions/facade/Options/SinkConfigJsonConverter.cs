using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Facade.Options;

/// <summary>Deserializes a sink entry into the concrete type matching its <c>kind</c>
/// discriminator — the "eventgrid | servicebus-queue | servicebus-topic" union from
/// docs/FACADE.md.</summary>
public sealed class SinkConfigJsonConverter : JsonConverter<SinkConfig>
{
    public override SinkConfig Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var node = JsonNode.Parse(ref reader) as JsonObject
            ?? throw new JsonException("sink entry must be a JSON object");

        var kind = node["kind"]?.GetValue<string>()
            ?? throw new JsonException("sink entry is missing required 'kind' field");

        return kind switch
        {
            "eventgrid" => node.Deserialize<EventGridSinkConfig>(options)!,
            "servicebus-queue" or "servicebus-topic" => node.Deserialize<ServiceBusSinkConfig>(options)!,
            _ => throw new JsonException($"unknown sink kind '{kind}'"),
        };
    }

    public override void Write(Utf8JsonWriter writer, SinkConfig value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, (object)value, value.GetType(), options);
}

using System.Text.Json;
using Integration.Abstractions;

namespace Preprocessing.Processing;

/// <summary>PipelineEnvelope wire format, camelCase to match the other .NET connectors.
/// Deserialization failure returns null rather than throwing so the trigger can dead-letter
/// a malformed body with a specific reason instead of letting the host retry it forever.</summary>
internal static class EnvelopeSerializer
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static PipelineEnvelope? TryDeserialize(BinaryData body)
    {
        try
        {
            return JsonSerializer.Deserialize<PipelineEnvelope>(body, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static BinaryData Serialize(PipelineEnvelope envelope) =>
        BinaryData.FromObjectAsJson(envelope, Options);
}

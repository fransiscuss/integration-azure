using System.Text;
using System.Text.Json;

namespace Integration.Transform;

/// <summary>RFC 4180-ish CSV → a JSON array of objects keyed by the header row. Quote-aware
/// (embedded commas and escaped quotes inside a quoted field), but does not support embedded
/// newlines inside a quoted field — good enough for the fixed-width extract files this
/// pipeline handles; swap in a full CSV library if that changes.</summary>
public sealed class CsvToJsonTransformer : ITransformer
{
    public string Name => "CsvToJson";

    public async Task TransformAsync(Stream input, Stream output, TransformContext context, CancellationToken ct)
    {
        using var reader = new StreamReader(input, Encoding.UTF8, leaveOpen: true);
        await using var writer = new Utf8JsonWriter(output);

        var header = await reader.ReadLineAsync(ct) ?? throw new InvalidDataException("csv input has no header row");
        var columns = ParseLine(header);

        writer.WriteStartArray();
        string? line;
        while ((line = await reader.ReadLineAsync(ct)) is not null)
        {
            if (line.Length == 0)
            {
                continue;
            }

            var values = ParseLine(line);
            writer.WriteStartObject();
            for (var i = 0; i < columns.Count; i++)
            {
                writer.WriteString(columns[i], i < values.Count ? values[i] : string.Empty);
            }

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        await writer.FlushAsync(ct);
    }

    private static List<string> ParseLine(string line)
    {
        var values = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (inQuotes)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    inQuotes = false;
                }
                else
                {
                    current.Append(c);
                }
            }
            else if (c == '"')
            {
                inQuotes = true;
            }
            else if (c == ',')
            {
                values.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        values.Add(current.ToString());
        return values;
    }
}

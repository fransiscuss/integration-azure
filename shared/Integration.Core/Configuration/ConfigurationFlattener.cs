using System.Text.Json.Nodes;

namespace Integration.Core.Configuration;

/// <summary>Flattens a parsed JSON/YAML document into the colon-separated key/value shape
/// <see cref="Microsoft.Extensions.Configuration"/> expects, the same convention the built-in
/// JSON configuration provider uses (arrays become <c>0</c>, <c>1</c>, … indices).</summary>
internal static class ConfigurationFlattener
{
    public static Dictionary<string, string?> Flatten(JsonNode? root, string? prefix = null)
    {
        var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        Visit(root, prefix, result);
        return result;
    }

    private static void Visit(JsonNode? node, string? path, Dictionary<string, string?> result)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (key, value) in obj)
                {
                    Visit(value, Join(path, key), result);
                }

                break;

            case JsonArray arr:
                for (var i = 0; i < arr.Count; i++)
                {
                    Visit(arr[i], Join(path, i.ToString()), result);
                }

                break;

            case JsonValue val when path is not null:
                result[path] = val.ToJsonString().Trim('"');
                break;
        }
    }

    private static string Join(string? prefix, string segment) =>
        string.IsNullOrEmpty(prefix) ? segment : $"{prefix}:{segment}";
}

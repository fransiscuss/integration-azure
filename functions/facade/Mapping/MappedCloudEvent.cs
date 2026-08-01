using System.Text.Json.Nodes;

namespace Facade.Mapping;

/// <summary><see cref="Envelope"/> is the full CloudEvent as a JSON object (used for
/// <c>structured</c> binding); <see cref="Attributes"/> is the flat attribute set (used for
/// <c>binary</c> binding, projected onto broker headers, and exposed to response templates
/// as <c>$ce.*</c>).</summary>
public sealed record MappedCloudEvent(JsonObject Envelope, IReadOnlyDictionary<string, string> Attributes, JsonNode? Data);

public sealed class FacadeMappingException(string attribute, string expression)
    : Exception($"cannot resolve required CloudEvent attribute '{attribute}' from expression '{expression}'")
{
    public string Attribute { get; } = attribute;
}

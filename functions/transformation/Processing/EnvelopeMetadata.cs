using System.Text.Json.Nodes;
using Integration.Abstractions;

namespace Transformation.Processing;

/// <summary>Projects an envelope into the JSON document that config templates are evaluated
/// against (<c>${$.publisher}</c>, <c>${$.tokens.ts}</c>, <c>${$.source.path}</c>, …). This is
/// the connector's half of the envelope contract: upstream captures filename tokens,
/// downstream templates consume them.</summary>
public static class EnvelopeMetadata
{
    public static JsonObject Build(PipelineEnvelope envelope)
    {
        var tokens = new JsonObject();
        foreach (var (key, value) in envelope.FileNameTokens)
        {
            tokens[key] = value;
        }

        return new JsonObject
        {
            ["eventId"] = envelope.EventId,
            ["publisher"] = envelope.Publisher,
            ["interface"] = envelope.InterfaceName,
            ["subscriber"] = envelope.Subscriber,
            ["fileName"] = FileNameOf(envelope.Source.Path),
            ["tokens"] = tokens,
            ["source"] = new JsonObject
            {
                ["accountUri"] = envelope.Source.AccountUri,
                ["container"] = envelope.Source.Container,
                ["path"] = envelope.Source.Path,
            },
        };
    }

    public static string FileNameOf(string path) =>
        path[(path.LastIndexOf('/') + 1)..];
}

namespace Transformation.Config;

/// <summary>The connector-instance config each <c>PipelineEnvelope</c> points at (via
/// <c>ConfigBlobUri</c>). Deserialized directly into a typed tree like the facade's route
/// table, since <c>ConfigurationFlattener</c> is internal to Integration.Core. See
/// config/transformation.sample.yaml for a worked example.</summary>
public sealed record TransformationInstanceConfig
{
    public required TransformerConfig Transformer { get; init; }

    /// <summary>Blob path templates, resolved against the envelope's source container and
    /// concatenated in order before transforming. Empty means "just the envelope source".</summary>
    public IReadOnlyList<string> Inputs { get; init; } = [];

    public required OutputConfig Output { get; init; }
}

public sealed record TransformerConfig
{
    /// <summary>Name registered in <c>Integration.Transform.TransformerRegistry</c>
    /// (<c>CsvToJson</c>, <c>JsonToJson</c>, <c>Xslt</c>, <c>Http</c>).</summary>
    public required string Name { get; init; }

    /// <summary>Transformer-specific settings, passed verbatim to
    /// <c>TransformContext.Properties</c> (e.g. <c>map.*</c> for JsonToJson, <c>endpoint</c>
    /// for Http, <c>xsltContent</c> for Xslt).</summary>
    public IReadOnlyDictionary<string, string> Settings { get; init; } = new Dictionary<string, string>();
}

public sealed record OutputConfig
{
    public required string Container { get; init; }

    /// <summary>Optional override; defaults to the envelope's source account.</summary>
    public string? AccountUri { get; init; }

    /// <summary>Template evaluated against the envelope metadata, e.g.
    /// <c>"${$.publisher}/${$.interface}/${$.tokens.ts}.json"</c>.</summary>
    public required string PathTemplate { get; init; }

    /// <summary>Queue the updated envelope is forwarded to.</summary>
    public required string Queue { get; init; }
}

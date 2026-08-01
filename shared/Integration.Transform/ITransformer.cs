namespace Integration.Transform;

/// <summary>Replaces the source repo's dependency on the private, un-vendored
/// <c>@zenergy/transformation-artifact</c> package — whose only observable surface is
/// <c>doTransform(stream, [publisher, interfaceName, subscriber], props)</c> — with an
/// in-process registry of named transformers, selected from connector-instance config
/// instead of hard-coded per interface. See <see cref="TransformerRegistry"/>.</summary>
public interface ITransformer
{
    public string Name { get; }

    public Task TransformAsync(Stream input, Stream output, TransformContext context, CancellationToken ct);
}

public sealed record TransformContext
{
    /// <summary>Transformer-specific settings from the connector-instance config, e.g. the
    /// field mapping for <see cref="JsonToJsonTransformer"/> or the endpoint for
    /// <see cref="HttpTransformer"/>.</summary>
    public IReadOnlyDictionary<string, string> Properties { get; init; } = new Dictionary<string, string>();

    /// <summary>Named-group filename tokens (e.g. <c>ts</c>) available to transformers that
    /// need them, mirroring the source repo's <c>additionalProperties</c> argument.</summary>
    public IReadOnlyDictionary<string, string> FileNameTokens { get; init; } = new Dictionary<string, string>();
}

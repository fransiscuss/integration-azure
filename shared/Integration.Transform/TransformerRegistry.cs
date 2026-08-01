namespace Integration.Transform;

public sealed class TransformerRegistry(IEnumerable<ITransformer> transformers)
{
    private readonly IReadOnlyDictionary<string, ITransformer> _byName =
        transformers.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);

    public ITransformer Resolve(string name) => _byName.TryGetValue(name, out var transformer)
        ? transformer
        : throw new KeyNotFoundException($"no transformer registered with name '{name}'. Known: {string.Join(", ", _byName.Keys)}");
}

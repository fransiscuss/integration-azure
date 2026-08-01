namespace Integration.Abstractions;

/// <summary>A blob storage location, kept as account/container/path rather than a single
/// URI so downstream connectors can rewrite the path without re-parsing it.</summary>
public sealed record BlobLocation
{
    public required string AccountUri { get; init; }

    public required string Container { get; init; }

    public required string Path { get; init; }

    public Uri ToUri() => new($"{AccountUri.TrimEnd('/')}/{Container}/{Path.TrimStart('/')}");

    /// <summary>Collapses duplicate slashes and re-splits container/path. Source repos that
    /// build paths by string concatenation (e.g. "{container}/{basedirectory}/{filename}")
    /// routinely produce "//" — this is where that gets normalised, once.</summary>
    public static (string Container, string Path) Rationalise(string container, string path)
    {
        var combined = System.Text.RegularExpressions.Regex.Replace($"{container}/{path}", "/{2,}", "/");
        var segments = combined.Split('/', 2);
        return (segments[0], segments.Length > 1 ? segments[1] : string.Empty);
    }
}

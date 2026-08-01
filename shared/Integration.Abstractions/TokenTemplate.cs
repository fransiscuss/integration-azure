using System.Text.RegularExpressions;

namespace Integration.Abstractions;

/// <summary>Renders <c>{name}</c> placeholders from <see cref="PipelineEnvelope.FileNameTokens"/>
/// (named regex-group captures from the originating filename, plus the well-known
/// <c>fileName</c>/<c>fileNameWithoutExtension</c> tokens added by <see cref="TokensWithFile"/>).
/// Unknown tokens are left in place so a misconfigured template shows up in the output path
/// instead of silently producing an empty segment.</summary>
public static partial class TokenTemplate
{
    public static string Render(string template, IReadOnlyDictionary<string, string> tokens) =>
        TokenPattern().Replace(template, m =>
            tokens.TryGetValue(m.Groups["name"].Value, out var value) ? value : m.Value);

    /// <summary>Adds the well-known file tokens derived from a blob path to a copy of the
    /// envelope's tokens. Envelope tokens win on a collision — a regex capture named
    /// <c>fileName</c> is deliberate, not an accident.</summary>
    public static Dictionary<string, string> TokensWithFile(IReadOnlyDictionary<string, string> tokens, string filePath)
    {
        var merged = new Dictionary<string, string>(tokens);
        var fileName = filePath.Split('/')[^1];
        merged.TryAdd("fileName", fileName);
        var dot = fileName.LastIndexOf('.');
        merged.TryAdd("fileNameWithoutExtension", dot > 0 ? fileName[..dot] : fileName);
        return merged;
    }

    [GeneratedRegex(@"\{(?<name>[A-Za-z0-9_]+)\}")]
    private static partial Regex TokenPattern();
}

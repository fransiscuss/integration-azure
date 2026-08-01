using System.Text.RegularExpressions;

namespace Publish.Polling;

/// <summary>Compiles the configured file pattern and pulls the named-group captures out of
/// a matched file name. Only named groups become tokens — positional groups have no stable
/// name to reference from a template.</summary>
public static class PublishFileMatcher
{
    public static Regex Compile(string pattern) =>
        new(pattern, RegexOptions.Compiled, TimeSpan.FromSeconds(5));

    public static IReadOnlyDictionary<string, string> ExtractTokens(Regex pattern, string fileName)
    {
        var tokens = new Dictionary<string, string>(StringComparer.Ordinal);
        var match = pattern.Match(fileName);
        if (!match.Success)
        {
            return tokens;
        }

        foreach (var groupName in pattern.GetGroupNames())
        {
            if (int.TryParse(groupName, out _))
            {
                continue;
            }

            var group = match.Groups[groupName];
            if (group.Success)
            {
                tokens[groupName] = group.Value;
            }
        }

        return tokens;
    }
}

using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Integration.Abstractions;

namespace Subscription.Routing;

/// <summary>Result of applying the configured subject regex: the four well-known groups
/// plus every other named capture (carried onto the outbound envelope as filename tokens).</summary>
internal sealed record ParsedSubject(
    string Container,
    string Publisher,
    string Interface,
    string FileName,
    IReadOnlyDictionary<string, string> Tokens);

/// <summary>Parses the blob-created event subject with the named-group regex from config —
/// the replacement for the source repo's positional <c>subject[4].split("-")[1]</c>, which
/// broke silently whenever a path segment gained a dash. The subject itself is rebuilt in
/// the canonical Event Grid shape from the envelope's <see cref="BlobLocation"/>, so the
/// configured pattern always matches the well-known
/// <c>/blobServices/default/containers/.../blobs/...</c> form.</summary>
internal static class SubjectParser
{
    private static readonly string[] WellKnownGroups = ["container", "publisher", "interface", "file"];

    private static readonly ConcurrentDictionary<string, Regex> PatternCache = new(StringComparer.Ordinal);

    public static string BuildSubject(BlobLocation source) =>
        $"/blobServices/default/containers/{source.Container}/blobs/{source.Path}";

    /// <summary>Returns <see langword="null"/> when the subject doesn't match or the pattern
    /// lacks one of the well-known groups — both mean the message cannot be routed.</summary>
    public static ParsedSubject? TryParse(string subject, string pattern)
    {
        var regex = PatternCache.GetOrAdd(pattern, static p =>
            new Regex(p, RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)));

        var match = regex.Match(subject);
        if (!match.Success)
        {
            return null;
        }

        var groups = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in regex.GetGroupNames())
        {
            // numbered groups duplicate the named ones; skip them
            if (int.TryParse(name, out _))
            {
                continue;
            }

            var group = match.Groups[name];
            if (group.Success)
            {
                groups[name] = group.Value;
            }
        }

        if (!groups.TryGetValue("container", out var container)
            || !groups.TryGetValue("publisher", out var publisher)
            || !groups.TryGetValue("interface", out var interfaceName)
            || !groups.TryGetValue("file", out var fileName))
        {
            return null;
        }

        var tokens = groups
            .Where(pair => !WellKnownGroups.Contains(pair.Key, StringComparer.Ordinal) || pair.Key == "file")
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

        return new ParsedSubject(container, publisher, interfaceName, fileName, tokens);
    }
}

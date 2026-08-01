using System.Text.RegularExpressions;

namespace Subscription.Routing;

/// <summary>One parsed <c>when</c> expression. The grammar is deliberately tiny —
/// <c>path != null</c>, <c>path == null</c>, <c>path == 'literal'</c> — so routing tables
/// stay readable by people who don't know the facade's full expression language.</summary>
internal sealed record RoutePredicate
{
    private static readonly Regex Grammar = new(
        @"^(?<path>[A-Za-z0-9_.\-]+)\s*(?<op>==|!=)\s*(?<value>null|'(?<literal>[^']*)')$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    private RoutePredicate(string path, string op, string? literal)
    {
        Path = path;
        Op = op;
        Literal = literal;
    }

    public string Path { get; }

    public string Op { get; }

    /// <summary><see langword="null"/> when the comparison target was the <c>null</c> keyword.</summary>
    public string? Literal { get; }

    public static bool IsValid(string expression) => TryParse(expression, out _);

    public static RoutePredicate Parse(string expression) =>
        TryParse(expression, out var predicate)
            ? predicate
            : throw new FormatException(
                $"'{expression}' is not a valid route predicate; expected \"path != null\", \"path == null\" or \"path == 'literal'\"");

    public bool Evaluate(IReadOnlyDictionary<string, string?> context)
    {
        context.TryGetValue(Path, out var value);
        return (Op, Literal) switch
        {
            ("!=", null) => value is not null,
            ("==", null) => value is null,
            ("==", _) => string.Equals(value, Literal, StringComparison.Ordinal),
            _ => false,
        };
    }

    private static bool TryParse(string expression, out RoutePredicate predicate)
    {
        var match = Grammar.Match(expression);
        // "!=" against a literal is rejected: "not equal to a value" reads as set-membership
        // in the source repo's configs, which this grammar intentionally cannot express.
        if (!match.Success || (match.Groups["op"].Value == "!=" && match.Groups["literal"].Success))
        {
            predicate = null!;
            return false;
        }

        predicate = new RoutePredicate(
            match.Groups["path"].Value,
            match.Groups["op"].Value,
            match.Groups["literal"].Success ? match.Groups["literal"].Value : null);
        return true;
    }
}

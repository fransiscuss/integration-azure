using Subscription.Options;

namespace Subscription.Routing;

/// <summary>Evaluates the declarative <c>routes:</c> branch table. Entries are tried in
/// order, first match wins; an entry without <c>when</c> is the <c>otherwise</c> fallback
/// and matches anything. Returns <see langword="null"/> when nothing matches — the caller
/// turns that into a dead-letter, never a silently dropped message.</summary>
internal static class RouteTableEvaluator
{
    public static string? Evaluate(IReadOnlyList<RouteConfig> routes, IReadOnlyDictionary<string, string?> context)
    {
        foreach (var route in routes)
        {
            if (route.When is null || RoutePredicate.Parse(route.When).Evaluate(context))
            {
                return route.Then;
            }
        }

        return null;
    }
}

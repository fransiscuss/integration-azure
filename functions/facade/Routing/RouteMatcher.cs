using Facade.Options;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Template;
using Microsoft.Extensions.Options;

namespace Facade.Routing;

/// <summary>Matches an inbound path against the configured route table using
/// <see cref="TemplateMatcher"/> — the same engine ASP.NET Core MVC uses — so route
/// templates support real constraints (<c>{orgId:guid}</c>) even though Azure Functions
/// itself only gives us one catch-all <c>{*path}</c> trigger route. First match wins, in
/// declared order.</summary>
public sealed class RouteMatcher
{
    private List<(RouteConfig Route, TemplateMatcher Matcher)> _entries;

    public RouteMatcher(IOptionsMonitor<FacadeOptions> options)
    {
        _entries = Build(options.CurrentValue);
        options.OnChange(o => _entries = Build(o));
    }

    public RouteMatch? Match(string method, string path)
    {
        foreach (var (route, matcher) in _entries)
        {
            if (!route.Methods.Contains(method, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            var values = new RouteValueDictionary();
            if (!matcher.TryMatch(path, values))
            {
                continue;
            }

            var routeValues = values.ToDictionary(kv => kv.Key, kv => kv.Value?.ToString() ?? string.Empty);
            return new RouteMatch(route, routeValues);
        }

        return null;
    }

    private static List<(RouteConfig, TemplateMatcher)> Build(FacadeOptions options)
    {
        var basePath = options.BasePath.Trim('/');
        return options.Routes
            .Select(r =>
            {
                var fullTemplate = string.IsNullOrEmpty(basePath) ? r.Route : $"{basePath}/{r.Route.TrimStart('/')}";
                var template = TemplateParser.Parse("/" + fullTemplate.TrimStart('/'));
                return (r, new TemplateMatcher(template, new RouteValueDictionary()));
            })
            .ToList();
    }
}

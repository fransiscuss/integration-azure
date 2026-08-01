using Facade.Options;

namespace Facade.Routing;

public sealed record RouteMatch(RouteConfig Route, IReadOnlyDictionary<string, string> RouteValues);

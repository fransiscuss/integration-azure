using Facade.Options;
using Facade.Routing;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Facade.Tests.Routing;

public sealed class RouteMatcherTests
{
    [Fact]
    public void MatchesSimpleRoute()
    {
        var matcher = CreateMatcher(routes: [Route("r1", "orders", "POST")]);

        var match = matcher.Match("POST", "/orders");

        match.ShouldNotBeNull();
        match.Route.Id.ShouldBe("r1");
    }

    [Fact]
    public void MethodMismatchReturnsNull()
    {
        var matcher = CreateMatcher(routes: [Route("r1", "orders", "POST")]);

        matcher.Match("GET", "/orders").ShouldBeNull();
    }

    [Fact]
    public void AppliesBasePath()
    {
        var matcher = CreateMatcher(
            basePath: "api/v1",
            routes: [Route("r1", "orders", "POST")]);

        var match = matcher.Match("POST", "/api/v1/orders");

        match.ShouldNotBeNull();
        match.Route.Id.ShouldBe("r1");
    }

    private static RouteMatcher CreateMatcher(string basePath = "", params RouteConfig[] routes)
    {
        var options = new FacadeOptions { BasePath = basePath, Routes = routes };
        var monitor = Substitute.For<IOptionsMonitor<FacadeOptions>>();
        monitor.CurrentValue.Returns(options);
        return new RouteMatcher(monitor);
    }

    private static RouteConfig Route(string id, string route, params string[] methods)
    {
        return new RouteConfig
        {
            Id = id,
            Route = route,
            Methods = methods,
            CloudEvent = new CloudEventMapping
            {
                Type = "test.type",
                Source = "/test/source",
                Id = "test-id",
            },
        };
    }
}

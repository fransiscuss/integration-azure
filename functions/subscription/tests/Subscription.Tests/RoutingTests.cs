using Shouldly;
using Subscription.Routing;
using Xunit;

namespace Subscription.Tests;

public sealed class SubjectParserTests
{
    private const string Pattern =
        @"^/blobServices/default/containers/(?<container>[^/]+)/blobs/(?<publisher>[^/]+)/(?<interface>[^/]+)/(?<file>.+)$";

    [Fact]
    public void ParsesWellKnownGroups()
    {
        var parsed = SubjectParser.TryParse(
            "/blobServices/default/containers/inbound/blobs/partner-a/invoices/INV_1.zip", Pattern);

        parsed.ShouldNotBeNull();
        parsed.Container.ShouldBe("inbound");
        parsed.Publisher.ShouldBe("partner-a");
        parsed.Interface.ShouldBe("invoices");
        parsed.FileName.ShouldBe("INV_1.zip");
    }

    [Fact]
    public void ExtraNamedGroupsBecomeTokens()
    {
        var parsed = SubjectParser.TryParse(
            "/blobServices/default/containers/inbound/blobs/partner-a/invoices/INV_20260131.zip",
            @"^/blobServices/default/containers/(?<container>[^/]+)/blobs/(?<publisher>[^/]+)/(?<interface>[^/]+)/(?<file>INV_(?<ts>\d{8})\.zip)$");

        parsed.ShouldNotBeNull();
        parsed.Tokens["ts"].ShouldBe("20260131");
        parsed.Tokens.ContainsKey("file").ShouldBeTrue();
        parsed.Tokens.ContainsKey("publisher").ShouldBeFalse();
    }

    [Fact]
    public void NonMatchingSubjectReturnsNull()
    {
        SubjectParser.TryParse("/something/else", Pattern).ShouldBeNull();
    }

    [Fact]
    public void PatternMissingAWellKnownGroupReturnsNull()
    {
        SubjectParser.TryParse(
            "/blobServices/default/containers/inbound/blobs/partner-a/invoices/INV_1.zip",
            @"^/blobServices/default/containers/(?<container>[^/]+)/blobs/(?<file>.+)$").ShouldBeNull();
    }

    [Fact]
    public void BuildSubjectUsesTheCanonicalEventGridShape()
    {
        SubjectParser.BuildSubject(new Integration.Abstractions.BlobLocation
        {
            AccountUri = "https://st.blob.core.windows.net",
            Container = "inbound",
            Path = "partner-a/invoices/INV_1.zip",
        }).ShouldBe("/blobServices/default/containers/inbound/blobs/partner-a/invoices/INV_1.zip");
    }
}

public sealed class RoutePredicateTests
{
    [Theory]
    [InlineData("input.compressed != null", true)]
    [InlineData("transform == null", true)]
    [InlineData("mode == 'fast'", true)]
    [InlineData("mode != 'fast'", false)] // rejected by design — reads as set membership
    [InlineData("input.compressed", false)]
    [InlineData("== null", false)]
    [InlineData("a === b", false)]
    public void GrammarAcceptsOnlyTheThreeForms(string expression, bool valid)
    {
        RoutePredicate.IsValid(expression).ShouldBe(valid);
    }

    [Fact]
    public void NotNullMatchesWhenPresent()
    {
        var context = new Dictionary<string, string?> { ["input.compressed"] = "x" };

        RoutePredicate.Parse("input.compressed != null").Evaluate(context).ShouldBeTrue();
        RoutePredicate.Parse("input.compressed == null").Evaluate(context).ShouldBeFalse();
    }

    [Fact]
    public void NullMatchesWhenAbsent()
    {
        var context = new Dictionary<string, string?>();

        RoutePredicate.Parse("transform == null").Evaluate(context).ShouldBeTrue();
        RoutePredicate.Parse("transform != null").Evaluate(context).ShouldBeFalse();
    }

    [Fact]
    public void LiteralComparisonIsOrdinal()
    {
        var context = new Dictionary<string, string?> { ["mode"] = "fast" };

        RoutePredicate.Parse("mode == 'fast'").Evaluate(context).ShouldBeTrue();
        RoutePredicate.Parse("mode == 'Fast'").Evaluate(context).ShouldBeFalse();
    }
}

public sealed class RouteTableEvaluatorTests
{
    [Fact]
    public void FirstMatchWins()
    {
        var routes = new[]
        {
            new Subscription.Options.RouteConfig { When = "a != null", Then = "Q1" },
            new Subscription.Options.RouteConfig { When = "b != null", Then = "Q2" },
        };
        var context = new Dictionary<string, string?> { ["a"] = "1", ["b"] = "2" };

        RouteTableEvaluator.Evaluate(routes, context).ShouldBe("Q1");
    }

    [Fact]
    public void EntryWithoutWhenIsTheOtherwiseFallback()
    {
        var routes = new[]
        {
            new Subscription.Options.RouteConfig { When = "a != null", Then = "Q1" },
            new Subscription.Options.RouteConfig { Then = "Q_FALLBACK" },
        };

        RouteTableEvaluator.Evaluate(routes, new Dictionary<string, string?>()).ShouldBe("Q_FALLBACK");
    }

    [Fact]
    public void NoMatchReturnsNull()
    {
        var routes = new[] { new Subscription.Options.RouteConfig { When = "a != null", Then = "Q1" } };

        RouteTableEvaluator.Evaluate(routes, new Dictionary<string, string?>()).ShouldBeNull();
    }
}

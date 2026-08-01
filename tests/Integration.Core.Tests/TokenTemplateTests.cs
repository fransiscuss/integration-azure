using Integration.Abstractions;
using Shouldly;
using Xunit;

namespace Integration.Core.Tests;

public sealed class TokenTemplateTests
{
    [Fact]
    public void RenderReplacesKnownTokens()
    {
        var tokens = new Dictionary<string, string> { ["ts"] = "20260131_120000" };

        TokenTemplate.Render("INV_{ts}.zip", tokens).ShouldBe("INV_20260131_120000.zip");
    }

    [Fact]
    public void RenderLeavesUnknownTokensInPlace()
    {
        TokenTemplate.Render("{missing}/file.zip", new Dictionary<string, string>())
            .ShouldBe("{missing}/file.zip");
    }

    [Fact]
    public void TokensWithFileAddsWellKnownTokens()
    {
        var tokens = TokenTemplate.TokensWithFile(new Dictionary<string, string>(), "inbound/INV_1.csv");

        tokens["fileName"].ShouldBe("INV_1.csv");
        tokens["fileNameWithoutExtension"].ShouldBe("INV_1");
    }

    [Fact]
    public void TokensWithFileKeepsExtensionlessNames()
    {
        var tokens = TokenTemplate.TokensWithFile(new Dictionary<string, string>(), "inbound/README");

        tokens["fileNameWithoutExtension"].ShouldBe("README");
    }

    [Fact]
    public void EnvelopeTokensWinOverWellKnownTokens()
    {
        var envelopeTokens = new Dictionary<string, string> { ["fileName"] = "from-regex" };

        var tokens = TokenTemplate.TokensWithFile(envelopeTokens, "inbound/other.csv");

        tokens["fileName"].ShouldBe("from-regex");
    }
}

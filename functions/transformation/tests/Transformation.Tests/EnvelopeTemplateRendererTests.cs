using Integration.Abstractions;
using Integration.Core.Expressions;
using Shouldly;
using Transformation.Processing;
using Xunit;

namespace Transformation.Tests;

public sealed class EnvelopeTemplateRendererTests
{
    private readonly EnvelopeTemplateRenderer _renderer = new(new ExpressionEvaluator());

    [Fact]
    public void RendersEnvelopeMetadataAndTokens()
    {
        var rendered = _renderer.Render("${$.publisher}/${$.interface}/${$.tokens.ts}.json", Envelope());

        rendered.ShouldBe("partner-a/invoices/20260131_120000.json");
    }

    [Fact]
    public void RendersSourcePathSegments()
    {
        var rendered = _renderer.Render("${$.source.container}/${$.fileName}", Envelope());

        rendered.ShouldBe("transformed/INV_1.csv");
    }

    [Fact]
    public void MissingValuesRenderEmpty()
    {
        var rendered = _renderer.Render("out/${$.tokens.missing}.json", Envelope());

        rendered.ShouldBe("out/.json");
    }

    private static PipelineEnvelope Envelope() => new()
    {
        EventId = "evt-1",
        Publisher = "partner-a",
        InterfaceName = "invoices",
        FileNameTokens = new Dictionary<string, string> { ["ts"] = "20260131_120000" },
        Source = new BlobLocation
        {
            AccountUri = "https://st.blob.core.windows.net",
            Container = "transformed",
            Path = "drops/INV_1.csv",
        },
    };
}

public sealed class EnvelopeMetadataTests
{
    [Fact]
    public void FileNameOfReturnsLastSegment()
    {
        EnvelopeMetadata.FileNameOf("a/b/c.csv").ShouldBe("c.csv");
        EnvelopeMetadata.FileNameOf("c.csv").ShouldBe("c.csv");
    }

    [Fact]
    public void BuildProjectsTheEnvelopeContract()
    {
        var metadata = EnvelopeMetadata.Build(new PipelineEnvelope
        {
            EventId = "evt-1",
            Publisher = "partner-a",
            InterfaceName = "invoices",
            Subscriber = "erp",
            FileNameTokens = new Dictionary<string, string> { ["ts"] = "t1" },
            Source = new BlobLocation
            {
                AccountUri = "https://st.blob.core.windows.net",
                Container = "inbound",
                Path = "drops/f.csv",
            },
        });

        metadata["publisher"]!.GetValue<string>().ShouldBe("partner-a");
        metadata["interface"]!.GetValue<string>().ShouldBe("invoices");
        metadata["subscriber"]!.GetValue<string>().ShouldBe("erp");
        metadata["fileName"]!.GetValue<string>().ShouldBe("f.csv");
        metadata["tokens"]!["ts"]!.GetValue<string>().ShouldBe("t1");
        metadata["source"]!["path"]!.GetValue<string>().ShouldBe("drops/f.csv");
    }
}

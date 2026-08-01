using Publish.Polling;
using Shouldly;
using Xunit;

namespace Publish.Tests.Polling;

public class PublishFileMatcherTests
{
    [Fact]
    public void Extracts_named_groups_as_tokens()
    {
        var pattern = PublishFileMatcher.Compile(@"^INV_(?<ts>\d{8}_\d{6})\.zip$");
        var tokens = PublishFileMatcher.ExtractTokens(pattern, "INV_20240115_093000.zip");
        tokens.ShouldBe(new Dictionary<string, string> { ["ts"] = "20240115_093000" });
    }

    [Fact]
    public void Extracts_multiple_named_groups()
    {
        var pattern = PublishFileMatcher.Compile(@"^(?<publisher>[A-Z]+)_(?<ts>\d{8})\.csv$");
        var tokens = PublishFileMatcher.ExtractTokens(pattern, "ACME_20240115.csv");
        tokens["publisher"].ShouldBe("ACME");
        tokens["ts"].ShouldBe("20240115");
    }

    [Fact]
    public void Returns_no_tokens_for_a_non_matching_name()
    {
        var pattern = PublishFileMatcher.Compile(@"^INV_(?<ts>\d{8}_\d{6})\.zip$");
        PublishFileMatcher.ExtractTokens(pattern, "notes.txt").ShouldBeEmpty();
    }

    [Fact]
    public void Positional_groups_are_not_tokens()
    {
        var pattern = PublishFileMatcher.Compile(@"^INV_(\d{8})\.zip$");
        PublishFileMatcher.ExtractTokens(pattern, "INV_20240115.zip").ShouldBeEmpty();
    }
}

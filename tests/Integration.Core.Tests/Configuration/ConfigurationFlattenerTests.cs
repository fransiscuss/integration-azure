using System.Text.Json.Nodes;
using Integration.Core.Configuration;
using Shouldly;
using Xunit;

namespace Integration.Core.Tests.Configuration;

public class ConfigurationFlattenerTests
{
    [Fact]
    public void Flattens_nested_objects_with_colon_separator()
    {
        var node = JsonNode.Parse("""{"sftp":{"host":"example.com","port":22}}""");
        var result = ConfigurationFlattener.Flatten(node);

        result["sftp:host"].ShouldBe("example.com");
        result["sftp:port"].ShouldBe("22");
    }

    [Fact]
    public void Flattens_arrays_with_numeric_indices()
    {
        var node = JsonNode.Parse("""{"destinations":[{"name":"a"},{"name":"b"}]}""");
        var result = ConfigurationFlattener.Flatten(node);

        result["destinations:0:name"].ShouldBe("a");
        result["destinations:1:name"].ShouldBe("b");
    }

    [Fact]
    public void Applies_section_prefix()
    {
        var node = JsonNode.Parse("""{"host":"example.com"}""");
        var result = ConfigurationFlattener.Flatten(node, "Integration");

        result["Integration:host"].ShouldBe("example.com");
    }
}

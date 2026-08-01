using Decompress.Options;
using Shouldly;
using Xunit;

namespace Decompress.Tests;

public sealed class DecompressOptionsValidatorTests
{
    private readonly DecompressOptionsValidator _validator = new();

    [Fact]
    public void ValidOptionsPass()
    {
        var result = _validator.Validate(new DecompressOptions
        {
            Output = new OutputOptions { Container = "temp", Queue = "transform-in" },
        });

        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void MissingOutputFails()
    {
        var result = _validator.Validate(new DecompressOptions { Output = null! });

        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.PropertyName == "Output");
    }

    [Fact]
    public void GuardLimitsMustBePositive()
    {
        var result = _validator.Validate(new DecompressOptions
        {
            Limits = new Integration.Connectors.Archive.ArchiveLimits { MaxEntries = 0, MaxCompressionRatio = 1 },
            Output = new OutputOptions { Container = "temp", Queue = "transform-in" },
        });

        result.IsValid.ShouldBeFalse();
        result.Errors.Select(e => e.PropertyName).ShouldBe(
            ["Limits.MaxEntries", "Limits.MaxCompressionRatio"], ignoreOrder: true);
    }
}

using Compress.Options;
using Shouldly;
using Xunit;

namespace Compress.Tests;

public sealed class CompressOptionsValidatorTests
{
    private readonly CompressOptionsValidator _validator = new();

    [Fact]
    public void ValidOptionsPass()
    {
        var result = _validator.Validate(new CompressOptions
        {
            OutputQueue = "postprocessing-in",
            OutputContainer = "compressed",
        });

        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void MissingRequiredSettingsFail()
    {
        var result = _validator.Validate(new CompressOptions
        {
            OutputQueue = "",
            OutputContainer = "",
        });

        result.IsValid.ShouldBeFalse();
        result.Errors.Select(e => e.PropertyName).ShouldBe(
            ["OutputQueue", "OutputContainer"], ignoreOrder: true);
    }

    [Fact]
    public void BlankTemplatesFail()
    {
        var result = _validator.Validate(new CompressOptions
        {
            OutputQueue = "postprocessing-in",
            OutputContainer = "compressed",
            OutputPathTemplate = "",
            EntryNameTemplate = " ",
        });

        result.IsValid.ShouldBeFalse();
    }
}

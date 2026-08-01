using Preprocessing.Options;
using Shouldly;
using Xunit;

namespace Preprocessing.Tests.Options;

public sealed class PreprocessingOptionsValidatorTests
{
    private static PreprocessingOptions Valid() => new()
    {
        InputQueue = "preprocessing-in",
        OutputQueue = "transformation-in",
        InputContainer = "encrypted",
        OutputContainer = "cleartext",
        DecryptionRequired = false,
    };

    [Fact]
    public void Accepts_a_minimal_pass_through_config()
    {
        new PreprocessingOptionsValidator().Validate(Valid()).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void Rejects_decryption_without_a_key_setting()
    {
        var options = Valid() with { DecryptionRequired = true };

        var result = new PreprocessingOptionsValidator().Validate(options);

        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.PropertyName == nameof(PreprocessingOptions.PrivateKeySettingName));
    }

    [Fact]
    public void Accepts_decryption_with_a_key_setting_and_no_passphrase()
    {
        var options = Valid() with { DecryptionRequired = true, PrivateKeySettingName = "PGP_PRIVATE_KEY" };

        new PreprocessingOptionsValidator().Validate(options).IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData(nameof(PreprocessingOptions.InputQueue))]
    [InlineData(nameof(PreprocessingOptions.OutputQueue))]
    [InlineData(nameof(PreprocessingOptions.InputContainer))]
    [InlineData(nameof(PreprocessingOptions.OutputContainer))]
    public void Rejects_empty_required_strings(string property)
    {
        var options = Valid() with
        {
            InputQueue = property == nameof(PreprocessingOptions.InputQueue) ? "" : Valid().InputQueue,
            OutputQueue = property == nameof(PreprocessingOptions.OutputQueue) ? "" : Valid().OutputQueue,
            InputContainer = property == nameof(PreprocessingOptions.InputContainer) ? "" : Valid().InputContainer,
            OutputContainer = property == nameof(PreprocessingOptions.OutputContainer) ? "" : Valid().OutputContainer,
        };

        var result = new PreprocessingOptionsValidator().Validate(options);

        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.PropertyName == property);
    }
}

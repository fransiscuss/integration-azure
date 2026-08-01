using Preprocessing.Options;
using Shouldly;
using Xunit;

namespace Preprocessing.Tests.Options;

public sealed class PreprocessingOptionsMergerTests
{
    private static readonly PreprocessingOptions Base = new()
    {
        InputQueue = "preprocessing-in",
        OutputQueue = "transformation-in",
        InputContainer = "encrypted",
        OutputContainer = "cleartext",
        DecryptionRequired = false,
        PrivateKeySettingName = "PGP_PRIVATE_KEY",
        PassphraseSettingName = null,
    };

    [Fact]
    public void Null_overrides_return_the_base_unchanged()
    {
        PreprocessingOptionsMerger.Merge(Base, null).ShouldBe(Base);
    }

    [Fact]
    public void Config_blob_overrides_every_set_field()
    {
        var overrides = new PreprocessingConfigOverrides
        {
            DecryptionRequired = true,
            OutputQueue = "compress-in",
            InputContainer = "partner-a-encrypted",
            OutputContainer = "partner-a-cleartext",
            PrivateKeySettingName = "PARTNER_A_PGP_KEY",
            PassphraseSettingName = "PARTNER_A_PGP_PASSPHRASE",
        };

        var merged = PreprocessingOptionsMerger.Merge(Base, overrides);

        merged.DecryptionRequired.ShouldBeTrue();
        merged.OutputQueue.ShouldBe("compress-in");
        merged.InputContainer.ShouldBe("partner-a-encrypted");
        merged.OutputContainer.ShouldBe("partner-a-cleartext");
        merged.PrivateKeySettingName.ShouldBe("PARTNER_A_PGP_KEY");
        merged.PassphraseSettingName.ShouldBe("PARTNER_A_PGP_PASSPHRASE");
    }

    [Fact]
    public void Absent_overrides_fall_back_to_the_base()
    {
        var merged = PreprocessingOptionsMerger.Merge(Base, new PreprocessingConfigOverrides { DecryptionRequired = true });

        merged.DecryptionRequired.ShouldBeTrue();
        merged.OutputQueue.ShouldBe(Base.OutputQueue);
        merged.InputContainer.ShouldBe(Base.InputContainer);
        merged.OutputContainer.ShouldBe(Base.OutputContainer);
        merged.PrivateKeySettingName.ShouldBe(Base.PrivateKeySettingName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_overrides_fall_back_to_the_base(string blank)
    {
        var merged = PreprocessingOptionsMerger.Merge(Base, new PreprocessingConfigOverrides { OutputContainer = blank });

        merged.OutputContainer.ShouldBe(Base.OutputContainer);
    }

    [Fact]
    public void Input_queue_is_never_overridden()
    {
        // PreprocessingConfigOverrides has no InputQueue property by design; this pins the
        // merge so it cannot silently grow one via a rename.
        typeof(PreprocessingConfigOverrides).GetProperty("InputQueue").ShouldBeNull();
    }
}

using Integration.Abstractions;
using Preprocessing.Options;
using Preprocessing.Processing;
using Shouldly;
using Xunit;

namespace Preprocessing.Tests.Processing;

public sealed class PreprocessingDeciderTests
{
    private static readonly PipelineEnvelope Envelope = new()
    {
        EventId = "evt-1",
        Publisher = "partner-a",
        InterfaceName = "invoices",
        Source = new BlobLocation
        {
            AccountUri = "https://stpayload.blob.core.windows.net",
            Container = "encrypted",
            Path = "in/2026/08/invoice-1.xml.pgp",
        },
    };

    private static PreprocessingOptions Options(bool decryptionRequired = true, string inputContainer = "encrypted") => new()
    {
        InputQueue = "preprocessing-in",
        OutputQueue = "transformation-in",
        InputContainer = inputContainer,
        OutputContainer = "cleartext",
        DecryptionRequired = decryptionRequired,
        PrivateKeySettingName = "PGP_PRIVATE_KEY",
        PassphraseSettingName = "PGP_PASSPHRASE",
    };

    [Fact]
    public void Passes_through_when_decryption_not_required()
    {
        var decision = PreprocessingDecider.Decide(Envelope, Options(decryptionRequired: false), privateKey: null);

        decision.Action.ShouldBe(PreprocessingAction.PassThrough);
        decision.DeadLetterReason.ShouldBeNull();
    }

    [Fact]
    public void Decrypts_when_required_and_key_present()
    {
        var decision = PreprocessingDecider.Decide(Envelope, Options(), privateKey: "-----BEGIN PGP PRIVATE KEY BLOCK-----");

        decision.Action.ShouldBe(PreprocessingAction.Decrypt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Dead_letters_when_decryption_required_but_key_missing(string? privateKey)
    {
        var decision = PreprocessingDecider.Decide(Envelope, Options(), privateKey);

        decision.Action.ShouldBe(PreprocessingAction.DeadLetter);
        decision.DeadLetterReason.ShouldBe("MissingDecryptionKey");
        decision.DeadLetterDescription.ShouldContain("PGP_PRIVATE_KEY");
    }

    [Fact]
    public void Dead_letters_when_source_container_does_not_match_config()
    {
        var decision = PreprocessingDecider.Decide(Envelope, Options(inputContainer: "other-container"), privateKey: "key");

        decision.Action.ShouldBe(PreprocessingAction.DeadLetter);
        decision.DeadLetterReason.ShouldBe("UnexpectedSourceContainer");
        decision.DeadLetterDescription.ShouldContain("encrypted");
        decision.DeadLetterDescription.ShouldContain("other-container");
    }

    [Fact]
    public void Container_mismatch_wins_over_missing_key()
    {
        // A misrouted message is dead-lettered for the routing reason, not the key reason.
        var decision = PreprocessingDecider.Decide(Envelope, Options(inputContainer: "other-container"), privateKey: null);

        decision.DeadLetterReason.ShouldBe("UnexpectedSourceContainer");
    }

    [Fact]
    public void Output_location_keeps_account_and_path_and_swaps_container()
    {
        var output = PreprocessingDecider.BuildOutputLocation(Envelope, Options());

        output.AccountUri.ShouldBe(Envelope.Source.AccountUri);
        output.Container.ShouldBe("cleartext");
        output.Path.ShouldBe("in/2026/08/invoice-1.xml.pgp");
    }

    [Fact]
    public void Output_location_rationalises_duplicate_slashes()
    {
        var messy = Envelope with { Source = Envelope.Source with { Path = "/in//invoice-2.pgp" } };

        var output = PreprocessingDecider.BuildOutputLocation(messy, Options());

        output.Path.ShouldBe("in/invoice-2.pgp");
    }

    [Fact]
    public void WithOutput_preserves_the_rest_of_the_envelope()
    {
        var output = PreprocessingDecider.BuildOutputLocation(Envelope, Options());

        var forwarded = Envelope.WithOutput(output);

        forwarded.EventId.ShouldBe(Envelope.EventId);
        forwarded.Publisher.ShouldBe(Envelope.Publisher);
        forwarded.InterfaceName.ShouldBe(Envelope.InterfaceName);
        forwarded.Source.ShouldBe(Envelope.Source);
        forwarded.Output.ShouldBe(output);
    }
}

using Integration.Abstractions;
using Preprocessing.Options;

namespace Preprocessing.Processing;

public enum PreprocessingAction
{
    PassThrough,
    Decrypt,
    DeadLetter,
}

public sealed record PreprocessingDecision
{
    public required PreprocessingAction Action { get; init; }

    public string? DeadLetterReason { get; init; }

    public string? DeadLetterDescription { get; init; }

    public static PreprocessingDecision PassThrough { get; } = new() { Action = PreprocessingAction.PassThrough };

    public static PreprocessingDecision Decrypt { get; } = new() { Action = PreprocessingAction.Decrypt };

    public static PreprocessingDecision DeadLetter(string reason, string description) =>
        new() { Action = PreprocessingAction.DeadLetter, DeadLetterReason = reason, DeadLetterDescription = description };
}

/// <summary>The decrypt-vs-pass-through-vs-dead-letter decision, kept pure (no SDK clients)
/// so the failure policy is unit-testable without standing up emulators.</summary>
internal static class PreprocessingDecider
{
    public static PreprocessingDecision Decide(PipelineEnvelope envelope, PreprocessingOptions options, string? privateKey)
    {
        if (!string.Equals(envelope.Source.Container, options.InputContainer, StringComparison.OrdinalIgnoreCase))
        {
            return PreprocessingDecision.DeadLetter(
                "UnexpectedSourceContainer",
                $"envelope source container '{envelope.Source.Container}' does not match configured input container '{options.InputContainer}'");
        }

        if (!options.DecryptionRequired)
        {
            return PreprocessingDecision.PassThrough;
        }

        return string.IsNullOrWhiteSpace(privateKey)
            ? PreprocessingDecision.DeadLetter(
                "MissingDecryptionKey",
                $"decryptionRequired is set but setting '{options.PrivateKeySettingName}' has no value")
            : PreprocessingDecision.Decrypt;
    }

    /// <summary>The cleartext lands next to the ciphertext path, in the output container of
    /// the same storage account — only the container changes, never the account or path.</summary>
    public static BlobLocation BuildOutputLocation(PipelineEnvelope envelope, PreprocessingOptions options)
    {
        var (container, path) = BlobLocation.Rationalise(options.OutputContainer, envelope.Source.Path);
        return new BlobLocation { AccountUri = envelope.Source.AccountUri, Container = container, Path = path };
    }
}

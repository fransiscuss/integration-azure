namespace Postprocessing.Options;

/// <summary>App-settings-backed config for one postprocessing instance, bound from the
/// <c>Postprocessing</c> configuration section. See config/postprocessing.sample.yaml for
/// the same shape as a document.</summary>
public sealed record PostprocessingOptions
{
    /// <summary>Queue the trigger listens on; referenced from the trigger attribute as
    /// <c>%Postprocessing:InputQueue%</c> so the queue name stays config, not code.</summary>
    public required string InputQueue { get; init; }

    public required string OutputQueue { get; init; }

    /// <summary>Blob endpoint (e.g. <c>https://acct.blob.core.windows.net</c>) of the account
    /// the encrypted payload is uploaded to. Becomes <see cref="Integration.Abstractions.BlobLocation.AccountUri"/>
    /// on the forwarded envelope.</summary>
    public required string OutputAccountEndpoint { get; init; }

    public required string OutputContainer { get; init; }

    /// <summary>Armored PGP public key of the recipient, deployed as a Key Vault reference
    /// app setting. Deliberately not validated at startup: a missing or unresolvable key
    /// dead-letters the message with a reason instead of stopping the host, so key rotation
    /// or a late-resolving vault reference surfaces per message in the DLQ.</summary>
    public string? RecipientPublicKey { get; init; }

    /// <summary>Suffix appended to the source blob path to form the output blob path.</summary>
    public string EncryptedFileSuffix { get; init; } = ".pgp";
}

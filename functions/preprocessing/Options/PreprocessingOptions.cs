namespace Preprocessing.Options;

/// <summary>Connector settings, bound from the <c>Preprocessing</c> configuration section
/// (app settings) and validated at host start. A connector-instance config blob referenced
/// by <c>PipelineEnvelope.ConfigBlobUri</c> can override everything except
/// <see cref="InputQueue"/> — the trigger binding is fixed at bind time, so the input queue
/// cannot be re-pointed per message.</summary>
public sealed record PreprocessingOptions
{
    public required string InputQueue { get; init; }

    public required string OutputQueue { get; init; }

    /// <summary>Container the envelope's source blob is expected in. A mismatch means the
    /// message landed on the wrong instance's queue and is dead-lettered, not processed.</summary>
    public required string InputContainer { get; init; }

    public required string OutputContainer { get; init; }

    public bool DecryptionRequired { get; init; }

    /// <summary>Name of the app setting holding the armored PGP private key (a Key Vault
    /// reference in deployed environments). Only consulted when
    /// <see cref="DecryptionRequired"/> is set.</summary>
    public string? PrivateKeySettingName { get; init; }

    /// <summary>Name of the app setting holding the private key's passphrase. Optional —
    /// pass <see langword="null"/> for keys without one.</summary>
    public string? PassphraseSettingName { get; init; }
}

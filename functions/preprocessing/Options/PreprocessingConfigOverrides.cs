namespace Preprocessing.Options;

/// <summary>The per-instance config blob's shape. Every field is optional; anything absent
/// falls back to the app-settings base in <see cref="PreprocessingOptionsMerger"/>. There is
/// deliberately no <c>InputQueue</c> here — see <see cref="PreprocessingOptions"/>.</summary>
internal sealed record PreprocessingConfigOverrides
{
    public bool? DecryptionRequired { get; init; }

    public string? OutputQueue { get; init; }

    public string? InputContainer { get; init; }

    public string? OutputContainer { get; init; }

    public string? PrivateKeySettingName { get; init; }

    public string? PassphraseSettingName { get; init; }
}

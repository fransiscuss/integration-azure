namespace Preprocessing.Options;

internal static class PreprocessingOptionsMerger
{
    public static PreprocessingOptions Merge(PreprocessingOptions baseOptions, PreprocessingConfigOverrides? overrides)
    {
        if (overrides is null)
        {
            return baseOptions;
        }

        return baseOptions with
        {
            OutputQueue = string.IsNullOrWhiteSpace(overrides.OutputQueue) ? baseOptions.OutputQueue : overrides.OutputQueue,
            InputContainer = string.IsNullOrWhiteSpace(overrides.InputContainer) ? baseOptions.InputContainer : overrides.InputContainer,
            OutputContainer = string.IsNullOrWhiteSpace(overrides.OutputContainer) ? baseOptions.OutputContainer : overrides.OutputContainer,
            PrivateKeySettingName = string.IsNullOrWhiteSpace(overrides.PrivateKeySettingName) ? baseOptions.PrivateKeySettingName : overrides.PrivateKeySettingName,
            PassphraseSettingName = string.IsNullOrWhiteSpace(overrides.PassphraseSettingName) ? baseOptions.PassphraseSettingName : overrides.PassphraseSettingName,
            DecryptionRequired = overrides.DecryptionRequired ?? baseOptions.DecryptionRequired,
        };
    }
}

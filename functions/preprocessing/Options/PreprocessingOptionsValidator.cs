using FluentValidation;

namespace Preprocessing.Options;

public sealed class PreprocessingOptionsValidator : AbstractValidator<PreprocessingOptions>
{
    public PreprocessingOptionsValidator()
    {
        RuleFor(o => o.InputQueue).NotEmpty();
        RuleFor(o => o.OutputQueue).NotEmpty();
        RuleFor(o => o.InputContainer).NotEmpty();
        RuleFor(o => o.OutputContainer).NotEmpty();
        RuleFor(o => o.PrivateKeySettingName)
            .NotEmpty()
            .When(o => o.DecryptionRequired)
            .WithMessage("PrivateKeySettingName is required when DecryptionRequired is true");
    }
}

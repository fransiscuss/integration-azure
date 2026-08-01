using FluentValidation;

namespace Postprocessing.Options;

public sealed class PostprocessingOptionsValidator : AbstractValidator<PostprocessingOptions>
{
    public PostprocessingOptionsValidator()
    {
        RuleFor(o => o.InputQueue).NotEmpty();
        RuleFor(o => o.OutputQueue).NotEmpty();
        RuleFor(o => o.OutputAccountEndpoint).NotEmpty();
        RuleFor(o => o.OutputContainer).NotEmpty();
        RuleFor(o => o.EncryptedFileSuffix).NotEmpty();
        // RecipientPublicKey is checked per message, not here — see the option's doc comment.
    }
}

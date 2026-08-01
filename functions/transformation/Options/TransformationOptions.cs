using FluentValidation;

namespace Transformation.Options;

/// <summary>Host-level settings for the transformation connector. The per-interface behaviour
/// (transformer, inputs, output shape) lives in the connector-instance config referenced by
/// each envelope, not here — see config/transformation.sample.yaml.</summary>
public sealed record TransformationOptions
{
    /// <summary>Queue the trigger listens on. The same section feeds the trigger binding
    /// (<c>%Transformation:InputQueue%</c>), so a rename is one setting, not two.</summary>
    public string InputQueue { get; init; } = string.Empty;
}

public sealed class TransformationOptionsValidator : AbstractValidator<TransformationOptions>
{
    public TransformationOptionsValidator()
    {
        RuleFor(o => o.InputQueue).NotEmpty();
    }
}

using FluentValidation;

namespace Sequence.Options;

public sealed record SequenceOptions
{
    /// <summary>Queue the envelope is released to once its turn comes.</summary>
    public required string OutputQueue { get; init; }

    /// <summary>How long a held message waits before its scheduled copy is redelivered.</summary>
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(30);
}

public sealed class SequenceOptionsValidator : AbstractValidator<SequenceOptions>
{
    public SequenceOptionsValidator()
    {
        RuleFor(x => x.OutputQueue).NotEmpty();
        RuleFor(x => x.RetryDelay).GreaterThan(TimeSpan.Zero);
    }
}

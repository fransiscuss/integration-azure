using Integration.Abstractions;

namespace Postprocessing.Processing;

public enum PostprocessingDecision
{
    Completed,
    Abandon,
    DeadLetter,
}

/// <summary>The outcome of one envelope's unit of work, returned instead of throwing so the
/// Function can translate it into a Service Bus settlement call. Expected failures are data,
/// not control flow.</summary>
public sealed record PostprocessingResult
{
    public required PostprocessingDecision Decision { get; init; }

    /// <summary>Where the encrypted payload landed; set only on <see cref="PostprocessingDecision.Completed"/>.</summary>
    public BlobLocation? Output { get; init; }

    public string? DeadLetterReason { get; init; }

    public string? DeadLetterDescription { get; init; }

    public static PostprocessingResult Completed(BlobLocation output) =>
        new() { Decision = PostprocessingDecision.Completed, Output = output };

    public static PostprocessingResult Abandon { get; } =
        new() { Decision = PostprocessingDecision.Abandon };

    public static PostprocessingResult DeadLetter(string reason, string description) =>
        new() { Decision = PostprocessingDecision.DeadLetter, DeadLetterReason = reason, DeadLetterDescription = description };
}

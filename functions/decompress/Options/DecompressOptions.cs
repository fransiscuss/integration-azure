using FluentValidation;
using Integration.Connectors.Archive;

namespace Decompress.Options;

/// <summary>Connector-instance config, bound from the <c>Decompress</c> configuration
/// section. See config/decompress.sample.yaml for the YAML shape and README.md for the
/// field reference.</summary>
public sealed record DecompressOptions
{
    /// <summary>Zip-bomb guards passed straight through to <c>IArchiveService</c>; unset
    /// values keep the shared library's conservative defaults.</summary>
    public ArchiveLimits Limits { get; init; } = new();

    public required OutputOptions Output { get; init; }
}

public sealed record OutputOptions
{
    /// <summary>Container holding extracted entries, in the same storage account as the
    /// source archive. Treated as temporary working space.</summary>
    public required string Container { get; init; }

    /// <summary>Prepended to every extracted entry's blob path, before the archive-name
    /// folder. Trailing slash optional.</summary>
    public string PathPrefix { get; init; } = string.Empty;

    /// <summary>Service Bus queue that receives one <c>PipelineEnvelope</c> per extracted
    /// entry.</summary>
    public required string Queue { get; init; }
}

public sealed class DecompressOptionsValidator : AbstractValidator<DecompressOptions>
{
    public DecompressOptionsValidator()
    {
        RuleFor(x => x.Limits).NotNull();
        RuleFor(x => x.Limits.MaxEntries).GreaterThan(0);
        RuleFor(x => x.Limits.MaxUncompressedBytesPerEntry).GreaterThan(0);
        RuleFor(x => x.Limits.MaxTotalUncompressedBytes).GreaterThan(0);
        RuleFor(x => x.Limits.MaxCompressionRatio).GreaterThan(1);

        RuleFor(x => x.Output).NotNull();
        RuleFor(x => x.Output!.Container).NotEmpty().When(x => x.Output is not null);
        RuleFor(x => x.Output!.Queue).NotEmpty().When(x => x.Output is not null);
    }
}

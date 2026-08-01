using FluentValidation;

namespace Compress.Options;

public sealed record CompressOptions
{
    public required string InputQueue { get; init; }

    public required string OutputQueue { get; init; }

    public required string OutputContainer { get; init; }

    /// <summary>Blob path template for the zip, e.g. <c>outbound/{fileName}.zip</c>. Tokens
    /// come from the envelope's named-group captures plus fileName/fileNameWithoutExtension.</summary>
    public string OutputPathTemplate { get; init; } = "{fileName}.zip";

    /// <summary>Entry name inside the zip. Defaults to the source file's own name.</summary>
    public string EntryNameTemplate { get; init; } = "{fileName}";
}

public sealed class CompressOptionsValidator : AbstractValidator<CompressOptions>
{
    public CompressOptionsValidator()
    {
        RuleFor(x => x.InputQueue).NotEmpty();
        RuleFor(x => x.OutputQueue).NotEmpty();
        RuleFor(x => x.OutputContainer).NotEmpty();
        RuleFor(x => x.OutputPathTemplate).NotEmpty();
        RuleFor(x => x.EntryNameTemplate).NotEmpty();
    }
}

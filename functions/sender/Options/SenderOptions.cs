using FluentValidation;

namespace Sender.Options;

public sealed record SenderOptions
{
    public required SftpOptions Sftp { get; init; }

    /// <summary>Remote directory the payload is uploaded to.</summary>
    public required string RemoteDirectory { get; init; }

    /// <summary>Remote file name. Tokens: envelope named-group captures plus
    /// fileName/fileNameWithoutExtension.</summary>
    public string FileNameTemplate { get; init; } = "{fileName}";

    public FlagFileOptions FlagFile { get; init; } = new();

    /// <summary>Optional completion notification. Null disables the publish entirely.</summary>
    public EventGridOptions? EventGrid { get; init; }
}

public sealed record SftpOptions
{
    public required string Host { get; init; }

    public int Port { get; init; } = 22;

    public required string Username { get; init; }

    /// <summary>Exactly one of Password/PrivateKey — enforced by the validator. Values are
    /// platform-resolved Key Vault references in deployed environments.</summary>
    public string? Password { get; init; }

    public string? PrivateKey { get; init; }

    public string? Passphrase { get; init; }
}

public sealed record FlagFileOptions
{
    /// <summary>When set, a flag file named <c>&lt;file&gt;&lt;Suffix&gt;</c> is written after
    /// the upload completes — the receiver's cue that the file is safe to pick up.</summary>
    public bool Enabled { get; init; }

    public string Suffix { get; init; } = ".flg";
}

public sealed record EventGridOptions
{
    public required string TopicEndpoint { get; init; }

    public required string EventType { get; init; }

    /// <summary>Event subject template; same tokens as <see cref="SenderOptions.FileNameTemplate"/>.</summary>
    public string SubjectTemplate { get; init; } = "{fileName}";
}

public sealed class SenderOptionsValidator : AbstractValidator<SenderOptions>
{
    public SenderOptionsValidator()
    {
        RuleFor(x => x.Sftp).NotNull();
        RuleFor(x => x.Sftp.Host).NotEmpty().When(x => x.Sftp is not null);
        RuleFor(x => x.Sftp.Username).NotEmpty().When(x => x.Sftp is not null);
        RuleFor(x => x.Sftp).Must(x => (x.Password is null) ^ (x.PrivateKey is null))
            .When(x => x.Sftp is not null)
            .WithMessage("Specify exactly one of Sftp:Password or Sftp:PrivateKey.");
        RuleFor(x => x.Sftp.Passphrase).Null().When(x => x.Sftp is not null && x.Sftp.PrivateKey is null)
            .WithMessage("Sftp:Passphrase is only valid alongside Sftp:PrivateKey.");
        RuleFor(x => x.RemoteDirectory).NotEmpty();
        RuleFor(x => x.FileNameTemplate).NotEmpty();
        RuleFor(x => x.FlagFile.Suffix).NotEmpty().When(x => x.FlagFile.Enabled);
        RuleFor(x => x.EventGrid!.TopicEndpoint).NotEmpty().When(x => x.EventGrid is not null);
        RuleFor(x => x.EventGrid!.EventType).NotEmpty().When(x => x.EventGrid is not null);
    }
}

using FluentValidation;

namespace Delivery.Options;

public sealed record DeliveryOptions
{
    public required SftpOptions Sftp { get; init; }

    public required string RemoteDirectory { get; init; }

    /// <summary>Remote file name. Tokens: envelope named-group captures plus
    /// fileName/fileNameWithoutExtension.</summary>
    public string FileNameTemplate { get; init; } = "{fileName}";

    public FlagFileOptions FlagFile { get; init; } = new();

    /// <summary>How long a not-yet-releasable message waits before its scheduled copy is
    /// redelivered. Non-blocking by design — the source repo slept in-process while holding
    /// the Service Bus lock; here the wait is a broker-side scheduled message.</summary>
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(30);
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
    public bool Enabled { get; init; }

    public string Suffix { get; init; } = ".flg";
}

public sealed class DeliveryOptionsValidator : AbstractValidator<DeliveryOptions>
{
    public DeliveryOptionsValidator()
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
        RuleFor(x => x.RetryDelay).GreaterThan(TimeSpan.Zero);
    }
}

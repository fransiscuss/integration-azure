using System.Text.RegularExpressions;
using FluentValidation;

namespace Publish.Options;

/// <summary>The whole publish config, bound from the <c>Publish</c> configuration section
/// (app settings <c>Publish__*</c>). Secret values are read already resolved — if an app
/// setting is a Key Vault reference, resolution happened before this record is populated.
/// See config/publish.sample.yaml for the YAML form and README.md for the field reference.</summary>
public sealed record PublishOptions
{
    public required SftpOptions Sftp { get; init; }

    public required string InDirectory { get; init; }

    /// <summary>Regex a remote file name must match. Named groups become tokens usable in
    /// destination filename templates as <c>$route['name']</c>.</summary>
    public required string FilePattern { get; init; }

    public TimeSpan MinAge { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary><c>archive</c>: move the remote file to <see cref="ArchiveDirectory"/> after
    /// a successful fan-out. <c>delete</c>: remove it.</summary>
    public string OnSuccess { get; init; } = "archive";

    public string? ArchiveDirectory { get; init; }

    public required IReadOnlyList<PublishDestination> Destinations { get; init; }

    public string Publisher { get; init; } = "publish";

    public string InterfaceName { get; init; } = "sftp-poll";
}

public sealed record SftpOptions
{
    public required string Host { get; init; }

    public int Port { get; init; } = 22;

    public required string Username { get; init; }

    public string? Password { get; init; }

    public string? PrivateKey { get; init; }

    public string? Passphrase { get; init; }
}

public sealed record PublishDestination
{
    public required string Container { get; init; }

    public string? PathPrefix { get; init; }

    /// <summary>Expression template rendered per file, e.g. <c>INV_${$route['ts']}.zip</c>.</summary>
    public required string FileNameTemplate { get; init; }
}

public sealed class PublishOptionsValidator : AbstractValidator<PublishOptions>
{
    public PublishOptionsValidator()
    {
        RuleFor(x => x.Sftp).NotNull();
        When(x => x.Sftp is not null, () =>
        {
            RuleFor(x => x.Sftp!.Host).NotEmpty();
            RuleFor(x => x.Sftp!.Port).InclusiveBetween(1, 65535);
            RuleFor(x => x.Sftp!.Username).NotEmpty();
            RuleFor(x => x.Sftp)
                .Must(s => (s!.Password is null) != (s.PrivateKey is null))
                .WithMessage("exactly one of sftp.password or sftp.privateKey must be set");
            RuleFor(x => x.Sftp!.Passphrase)
                .Null()
                .Unless(x => x.Sftp!.PrivateKey is not null)
                .WithMessage("sftp.passphrase is only valid together with sftp.privateKey");
        });

        RuleFor(x => x.InDirectory).NotEmpty();
        RuleFor(x => x.FilePattern).NotEmpty();
        RuleFor(x => x.FilePattern)
            .Must(BeAValidRegex)
            .When(x => !string.IsNullOrEmpty(x.FilePattern))
            .WithMessage("filePattern is not a valid regex");
        RuleFor(x => x.MinAge).GreaterThanOrEqualTo(TimeSpan.Zero);
        RuleFor(x => x.OnSuccess)
            .Must(v => v is "archive" or "delete")
            .WithMessage("onSuccess must be 'archive' or 'delete'");
        RuleFor(x => x.ArchiveDirectory)
            .NotEmpty()
            .When(x => x.OnSuccess == "archive")
            .WithMessage("archiveDirectory is required when onSuccess is 'archive'");
        RuleFor(x => x.Destinations).NotNull().NotEmpty();
        RuleForEach(x => x.Destinations).ChildRules(d =>
        {
            d.RuleFor(x => x.Container).NotEmpty();
            d.RuleFor(x => x.FileNameTemplate).NotEmpty();
        });
    }

    private static bool BeAValidRegex(string? pattern)
    {
        try
        {
            _ = new Regex(pattern!, RegexOptions.None, TimeSpan.FromSeconds(1));
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}

namespace Integration.Connectors.Sftp;

/// <summary>Resolved SFTP credentials — exactly one of <see cref="Password"/> or
/// <see cref="PrivateKey"/>, enforced by each connector's FluentValidation validator, not
/// here. Values are already resolved from Key Vault by the time they reach this type;
/// nothing here reads a secret store.</summary>
public sealed record SftpCredentials
{
    public required string Host { get; init; }

    public int Port { get; init; } = 22;

    public required string Username { get; init; }

    public string? Password { get; init; }

    public string? PrivateKey { get; init; }

    public string? Passphrase { get; init; }

    public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(30);
}

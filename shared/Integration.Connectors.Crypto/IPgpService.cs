namespace Integration.Connectors.Crypto;

public interface IPgpService
{
    public Task EncryptAsync(Stream input, Stream output, string publicKeyArmored, CancellationToken ct);

    public Task DecryptAsync(Stream input, Stream output, string privateKeyArmored, string? passphrase, CancellationToken ct);
}

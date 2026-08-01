using PgpCore;

namespace Integration.Connectors.Crypto;

/// <summary>Streamed PGP encrypt/decrypt. Keys are passed in already resolved from Key
/// Vault — this type never reads a secret store, keeping it testable with throwaway
/// keypairs. Streaming avoids the source repo's full-buffer <c>openpgp</c> decrypt, which
/// holds the entire file in memory.</summary>
public sealed class PgpCoreService : IPgpService
{
    public async Task EncryptAsync(Stream input, Stream output, string publicKeyArmored, CancellationToken ct)
    {
        using var publicKeyStream = ToStream(publicKeyArmored);
        var encryptionKeys = new EncryptionKeys(publicKeyStream);
        using var pgp = new PGP(encryptionKeys);
        await pgp.EncryptAsync(input, output);
    }

    public async Task DecryptAsync(Stream input, Stream output, string privateKeyArmored, string? passphrase, CancellationToken ct)
    {
        using var privateKeyStream = ToStream(privateKeyArmored);
        var encryptionKeys = new EncryptionKeys(privateKeyStream, passphrase ?? string.Empty);
        using var pgp = new PGP(encryptionKeys);
        await pgp.DecryptAsync(input, output);
    }

    private static MemoryStream ToStream(string armoredKey) =>
        new(System.Text.Encoding.UTF8.GetBytes(armoredKey));
}

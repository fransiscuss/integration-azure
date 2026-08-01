using System.Text;
using System.Text.RegularExpressions;
using Renci.SshNet;

namespace Integration.Connectors.Sftp;

/// <summary>SSH.NET-backed <see cref="ISftpClient"/>. One instance per invocation — connects
/// lazily on first use and disposes the underlying session with the instance.</summary>
public sealed class SshNetSftpClient : ISftpClient, IAsyncDisposable
{
    private readonly SftpCredentials _credentials;
    private readonly Lazy<SftpClient> _client;

    public SshNetSftpClient(SftpCredentials credentials)
    {
        _credentials = credentials;
        _client = new Lazy<SftpClient>(CreateClient);
    }

    private SftpClient Client
    {
        get
        {
            var client = _client.Value;
            if (!client.IsConnected)
            {
                client.Connect();
            }

            return client;
        }
    }

    public Task<IReadOnlyList<SftpFileInfo>> ListAsync(string directory, Regex pattern, TimeSpan minAge, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var cutoff = DateTime.UtcNow - minAge;
        var files = Client.ListDirectory(directory)
            .Where(f => f.IsRegularFile && pattern.IsMatch(f.Name) && f.LastWriteTimeUtc <= cutoff)
            .Select(f => new SftpFileInfo(f.FullName, f.Name, f.Length, f.LastWriteTimeUtc))
            .OrderBy(f => f.LastModifiedUtc)
            .ToList();

        return Task.FromResult<IReadOnlyList<SftpFileInfo>>(files);
    }

    public Task<Stream> OpenReadAsync(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult<Stream>(Client.OpenRead(path));
    }

    public async Task UploadAtomicAsync(Stream content, string directory, string finalName, CancellationToken ct)
    {
        var tempName = $"0000{Convert.ToBase64String(Encoding.UTF8.GetBytes(finalName)).TrimEnd('=').Replace('/', '_')}.tmp";
        var tempPath = $"{directory.TrimEnd('/')}/{tempName}";
        var finalPath = $"{directory.TrimEnd('/')}/{finalName}";

        await EnsureDirectoryAsync(directory, ct);
        await Task.Run(() => Client.UploadFile(content, tempPath, canOverride: true), ct);

        try
        {
            Client.RenameFile(tempPath, finalPath, isPosix: true);
        }
        catch (NotSupportedException)
        {
            Client.RenameFile(tempPath, finalPath);
        }
    }

    public async Task PutFlagFileAsync(string directory, string forFileName, string suffix, CancellationToken ct)
    {
        var flagPath = $"{directory.TrimEnd('/')}/{forFileName}{suffix}";
        using var empty = new MemoryStream();
        await Task.Run(() => Client.UploadFile(empty, flagPath, canOverride: true), ct);
    }

    public Task RenameAsync(string fromPath, string toPath, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Client.RenameFile(fromPath, toPath);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Client.DeleteFile(path);
        return Task.CompletedTask;
    }

    public Task EnsureDirectoryAsync(string directory, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!Client.Exists(directory))
        {
            Client.CreateDirectory(directory);
        }

        return Task.CompletedTask;
    }

    private SftpClient CreateClient()
    {
        var methods = new List<Renci.SshNet.AuthenticationMethod>();
        if (_credentials.PrivateKey is not null)
        {
            using var keyStream = new MemoryStream(Encoding.UTF8.GetBytes(_credentials.PrivateKey));
            var keyFile = string.IsNullOrEmpty(_credentials.Passphrase)
                ? new PrivateKeyFile(keyStream)
                : new PrivateKeyFile(keyStream, _credentials.Passphrase);
            methods.Add(new PrivateKeyAuthenticationMethod(_credentials.Username, keyFile));
        }
        else
        {
            methods.Add(new PasswordAuthenticationMethod(_credentials.Username, _credentials.Password));
        }

        var connectionInfo = new ConnectionInfo(_credentials.Host, _credentials.Port, _credentials.Username, methods.ToArray())
        {
            Timeout = _credentials.ConnectTimeout,
        };

        return new SftpClient(connectionInfo);
    }

    public ValueTask DisposeAsync()
    {
        if (_client.IsValueCreated)
        {
            _client.Value.Dispose();
        }

        return ValueTask.CompletedTask;
    }
}

namespace Integration.Connectors.Http.Auth;

public interface IRequestAuthenticator
{
    public Task ApplyAsync(HttpRequestMessage request, ReadOnlyMemory<byte> body, CancellationToken ct);
}

using System.Net.Http.Json;
using Integration.Connectors.Http.Auth;
using Polly;

namespace Integration.Connectors.Http;

/// <summary>Generalised replacement for the source repo's JDE-specific
/// <c>axios.post(JDE_GL_API_ENDPOINT, ...)</c> and Teams-specific webhook POST — one client,
/// pluggable auth, wrapped in the shared resilience pipeline. Used by <c>apidelivery</c> and
/// <c>webhookdelivery</c>.</summary>
public sealed class AuthenticatedApiClient(HttpClient httpClient, IRequestAuthenticator authenticator, ResiliencePipeline resilience)
{
    public async Task<HttpResponseMessage> PostJsonAsync<T>(Uri endpoint, T payload, IReadOnlyDictionary<string, string>? headers, CancellationToken ct)
    {
        return await resilience.ExecuteAsync(async token =>
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = JsonContent.Create(payload),
            };

            if (headers is not null)
            {
                foreach (var (key, value) in headers)
                {
                    request.Headers.TryAddWithoutValidation(key, value);
                }
            }

            var body = request.Content is null ? ReadOnlyMemory<byte>.Empty : await request.Content.ReadAsByteArrayAsync(token);
            await authenticator.ApplyAsync(request, body, token);

            return await httpClient.SendAsync(request, token);
        }, ct);
    }
}

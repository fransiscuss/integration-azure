using System.Net.Http.Headers;
using System.Security.Cryptography;
using Azure.Core;
using Azure.Identity;

namespace Integration.Connectors.Http.Auth;

public static class RequestAuthenticatorFactory
{
    public static IRequestAuthenticator Create(OutboundAuthOptions options, TokenCredential? credential = null) =>
        options.Mode switch
        {
            OutboundAuthMode.None => new NoneAuthenticator(),
            OutboundAuthMode.ApiKey => new ApiKeyAuthenticator(options.ApiKeyHeaderName ?? "x-api-key", options.ApiKeyValue ?? string.Empty),
            OutboundAuthMode.Hmac => new HmacAuthenticator(options.HmacHeaderName ?? "x-signature", options.HmacSecret ?? string.Empty),
            OutboundAuthMode.AadClientCredentials => new AadTokenAuthenticator(credential ?? new DefaultAzureCredential(), options.TokenScope
                ?? throw new InvalidOperationException("TokenScope is required for AadClientCredentials auth")),
            _ => throw new NotSupportedException($"unsupported auth mode '{options.Mode}'"),
        };

    private sealed class NoneAuthenticator : IRequestAuthenticator
    {
        public Task ApplyAsync(HttpRequestMessage request, ReadOnlyMemory<byte> body, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class ApiKeyAuthenticator(string headerName, string value) : IRequestAuthenticator
    {
        public Task ApplyAsync(HttpRequestMessage request, ReadOnlyMemory<byte> body, CancellationToken ct)
        {
            request.Headers.TryAddWithoutValidation(headerName, value);
            return Task.CompletedTask;
        }
    }

    private sealed class HmacAuthenticator(string headerName, string secret) : IRequestAuthenticator
    {
        public Task ApplyAsync(HttpRequestMessage request, ReadOnlyMemory<byte> body, CancellationToken ct)
        {
            var key = System.Text.Encoding.UTF8.GetBytes(secret);
            var signature = Convert.ToHexStringLower(HMACSHA256.HashData(key, body.Span));
            request.Headers.TryAddWithoutValidation(headerName, signature);
            return Task.CompletedTask;
        }
    }

    /// <summary>Caches the token until shortly before expiry so a burst of deliveries does
    /// not re-authenticate per call.</summary>
    private sealed class AadTokenAuthenticator(TokenCredential credential, string scope) : IRequestAuthenticator, IDisposable
    {
        private AccessToken? _cached;
        private readonly SemaphoreSlim _lock = new(1, 1);

        public async Task ApplyAsync(HttpRequestMessage request, ReadOnlyMemory<byte> body, CancellationToken ct)
        {
            var token = await GetTokenAsync(ct);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        public void Dispose() => _lock.Dispose();

        private async Task<string> GetTokenAsync(CancellationToken ct)
        {
            if (_cached is { } cached && cached.ExpiresOn > DateTimeOffset.UtcNow.AddMinutes(2))
            {
                return cached.Token;
            }

            await _lock.WaitAsync(ct);
            try
            {
                if (_cached is { } stillCached && stillCached.ExpiresOn > DateTimeOffset.UtcNow.AddMinutes(2))
                {
                    return stillCached.Token;
                }

                var token = await credential.GetTokenAsync(new TokenRequestContext([scope]), ct);
                _cached = token;
                return token.Token;
            }
            finally
            {
                _lock.Release();
            }
        }
    }
}

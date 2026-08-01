using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text;
using Facade.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Facade.Auth;

/// <summary>Per-route auth, since the HTTP trigger itself is anonymous (see
/// <c>Functions/FacadeFunction.cs</c>) — this is what makes auth mode configurable per
/// endpoint from a single function instead of one <c>AuthorizationLevel</c> for the whole app.</summary>
public sealed class RouteAuthenticator(IConfiguration configuration)
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, ConfigurationManager<OpenIdConnectConfiguration>> JwksManagers = new();

    public async Task<AuthResult> AuthenticateAsync(
        AuthConfig auth,
        IReadOnlyDictionary<string, string> headers,
        ReadOnlyMemory<byte> body,
        CancellationToken ct)
    {
        return auth.Mode switch
        {
            AuthMode.None => AuthResult.Ok(),
            AuthMode.FunctionKey => CheckSharedSecret(auth, headers, "x-functions-key"),
            AuthMode.ApiKey => CheckSharedSecret(auth, headers, auth.HeaderName),
            AuthMode.Hmac => CheckHmac(auth, headers, body),
            AuthMode.AadJwt => await CheckAadJwtAsync(auth, headers, ct),
            _ => AuthResult.Fail($"unsupported auth mode '{auth.Mode}'"),
        };
    }

    private AuthResult CheckSharedSecret(AuthConfig auth, IReadOnlyDictionary<string, string> headers, string headerName)
    {
        var expected = ResolveSecret(auth);
        if (!headers.TryGetValue(headerName, out var provided) || provided != expected)
        {
            return AuthResult.Fail($"missing or invalid '{headerName}' header");
        }

        return AuthResult.Ok();
    }

    private AuthResult CheckHmac(AuthConfig auth, IReadOnlyDictionary<string, string> headers, ReadOnlyMemory<byte> body)
    {
        var headerName = string.IsNullOrEmpty(auth.HeaderName) ? "x-signature" : auth.HeaderName;
        if (!headers.TryGetValue(headerName, out var provided))
        {
            return AuthResult.Fail($"missing '{headerName}' header");
        }

        var secret = ResolveSecret(auth);
        var expected = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body.Span));
        return string.Equals(provided, expected, StringComparison.OrdinalIgnoreCase)
            ? AuthResult.Ok()
            : AuthResult.Fail("signature mismatch");
    }

    private static async Task<AuthResult> CheckAadJwtAsync(AuthConfig auth, IReadOnlyDictionary<string, string> headers, CancellationToken ct)
    {
        if (auth.Issuer is null || auth.Audience is null)
        {
            return AuthResult.Fail("route auth is missing issuer/audience configuration");
        }

        if (!headers.TryGetValue("authorization", out var authHeader) || !authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return AuthResult.Fail("missing bearer token");
        }

        var token = authHeader["Bearer ".Length..].Trim();
        var manager = JwksManagers.GetOrAdd(auth.Issuer, issuer => new ConfigurationManager<OpenIdConnectConfiguration>(
            $"{issuer.TrimEnd('/')}/.well-known/openid-configuration",
            new OpenIdConnectConfigurationRetriever()));

        var openIdConfig = await manager.GetConfigurationAsync(ct);
        var handler = new JwtSecurityTokenHandler();
        var validationParameters = new TokenValidationParameters
        {
            ValidIssuer = auth.Issuer,
            ValidAudience = auth.Audience,
            IssuerSigningKeys = openIdConfig.SigningKeys,
            ValidateLifetime = true,
        };

        System.Security.Claims.ClaimsPrincipal principal;
        try
        {
            principal = handler.ValidateToken(token, validationParameters, out _);
        }
        catch (SecurityTokenException ex)
        {
            return AuthResult.Fail($"token validation failed: {ex.Message}");
        }

        if (auth.RequiredScopes.Count == 0)
        {
            return AuthResult.Ok();
        }

        var grantedScopes = (principal.FindFirst("scp")?.Value ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .ToHashSet(StringComparer.Ordinal);

        return auth.RequiredScopes.All(grantedScopes.Contains)
            ? AuthResult.Ok()
            : AuthResult.Fail($"token is missing required scope(s): {string.Join(", ", auth.RequiredScopes.Except(grantedScopes))}");
    }

    private string ResolveSecret(AuthConfig auth)
    {
        if (auth.SecretSettingName is null)
        {
            throw new InvalidOperationException("route auth is missing secretSettingName");
        }

        return configuration[auth.SecretSettingName]
            ?? throw new InvalidOperationException($"app setting '{auth.SecretSettingName}' is not configured");
    }
}

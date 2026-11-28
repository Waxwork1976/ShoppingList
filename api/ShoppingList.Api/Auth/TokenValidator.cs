using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace ShoppingList.Api.Auth;

public interface ITokenValidator
{
    Task<TokenCheck> ValidateAsync(string token, CancellationToken ct = default);
}

public sealed record TokenCheck(bool IsValid, UserInfo? User, string? Error)
{
    public static TokenCheck Fail(string error) => new(false, null, error);
}

/// <summary>
/// Validates Microsoft Entra ID (v2.0) access tokens issued for this API: signature against the
/// published signing keys, issuer (per tenant), audience, lifetime and the required delegated scope.
/// </summary>
public sealed class EntraTokenValidator : ITokenValidator
{
    private readonly AppOptions _options;
    private readonly ConfigurationManager<OpenIdConnectConfiguration> _metadata;
    private readonly JsonWebTokenHandler _handler = new() { MapInboundClaims = false };

    public EntraTokenValidator(AppOptions options)
    {
        _options = options;
        _metadata = new ConfigurationManager<OpenIdConnectConfiguration>(
            $"{options.AuthAuthority}/.well-known/openid-configuration",
            new OpenIdConnectConfigurationRetriever(),
            new HttpDocumentRetriever { RequireHttps = true });
    }

    public async Task<TokenCheck> ValidateAsync(string token, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_options.AuthClientId)) return TokenCheck.Fail("auth_not_configured");

        var result = await ValidateOnceAsync(token, ct);
        if (!result.IsValid && result.Exception is SecurityTokenSignatureKeyNotFoundException)
        {
            // Keys rotate: refresh the metadata once and retry.
            _metadata.RequestRefresh();
            result = await ValidateOnceAsync(token, ct);
        }
        if (!result.IsValid) return TokenCheck.Fail(result.Exception?.GetType().Name ?? "invalid_token");

        var identity = result.ClaimsIdentity;
        if (!HasScope(identity, _options.AuthScope)) return TokenCheck.Fail("missing_scope");

        var user = UserInfo.FromClaims(identity);
        if (string.IsNullOrEmpty(user.Id)) return TokenCheck.Fail("missing_subject");
        return new TokenCheck(true, user, null);
    }

    private async Task<TokenValidationResult> ValidateOnceAsync(string token, CancellationToken ct)
    {
        var config = await _metadata.GetConfigurationAsync(ct);
        var parameters = new TokenValidationParameters
        {
            ValidAudiences = [_options.AuthClientId, $"api://{_options.AuthClientId}"],
            IssuerSigningKeys = config.SigningKeys,
            ValidateIssuerSigningKey = true,
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(2),
            IssuerValidator = (issuer, securityToken, _) =>
            {
                var tid = (securityToken as JsonWebToken)?.TryGetClaim("tid", out var c) == true ? c.Value : null;
                if (IssuerRules.IsValid(issuer, tid, _options.AuthAllowedTenants)) return issuer;
                throw new SecurityTokenInvalidIssuerException($"Issuer {issuer} is not accepted.");
            },
        };
        return await _handler.ValidateTokenAsync(token, parameters);
    }

    public static bool HasScope(ClaimsIdentity identity, string scope)
    {
        var scp = identity.FindFirst("scp")?.Value ?? identity.FindFirst("http://schemas.microsoft.com/identity/claims/scope")?.Value;
        return scp is not null && scp.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(scope, StringComparer.Ordinal);
    }
}

public static class IssuerRules
{
    /// <summary>
    /// Entra v2.0 issuers have the form https://login.microsoftonline.com/{tenant id}/v2.0, where the tenant id
    /// must equal the token's tid claim (personal accounts use the fixed consumer tenant id).
    /// </summary>
    public static bool IsValid(string issuer, string? tid, IReadOnlyList<string> allowedTenants)
    {
        if (string.IsNullOrWhiteSpace(tid) || !Guid.TryParse(tid, out _)) return false;
        if (!string.Equals(issuer, $"https://login.microsoftonline.com/{tid}/v2.0", StringComparison.Ordinal)) return false;
        return allowedTenants.Count == 0 || allowedTenants.Contains(tid, StringComparer.OrdinalIgnoreCase);
    }
}

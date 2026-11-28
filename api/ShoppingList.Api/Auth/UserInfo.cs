using System.Security.Claims;

namespace ShoppingList.Api.Auth;

/// <summary>The signed-in user, taken from a validated access token.</summary>
public sealed record UserInfo(string Id, string Email, string Name, string TenantId)
{
    public static UserInfo FromClaims(ClaimsIdentity identity)
    {
        string? Claim(params string[] types) =>
            types.Select(t => identity.FindFirst(t)?.Value).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

        var oid = Claim("oid", "http://schemas.microsoft.com/identity/claims/objectidentifier", "sub") ?? "";
        var email = Claim("preferred_username", "email", "upn", ClaimTypes.Email) ?? "";
        var name = Claim("name", ClaimTypes.Name) ?? email;
        var tid = Claim("tid", "http://schemas.microsoft.com/identity/claims/tenantid") ?? "";
        return new UserInfo(oid, email, name, tid);
    }
}

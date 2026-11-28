using System.Security.Claims;
using ShoppingList.Api.Auth;
using ShoppingList.Api.Logic;

namespace ShoppingList.Api.Tests;

public class AuthTests
{
    private const string Tenant = "72f988bf-86f1-41af-91ab-2d7cd011db47";
    private const string Consumers = "9188040d-6c67-4c5b-b112-36a304b66dad";

    [Fact]
    public void Issuer_must_match_the_token_tenant()
    {
        Assert.True(IssuerRules.IsValid($"https://login.microsoftonline.com/{Tenant}/v2.0", Tenant, []));
        Assert.True(IssuerRules.IsValid($"https://login.microsoftonline.com/{Consumers}/v2.0", Consumers, []));
        Assert.False(IssuerRules.IsValid($"https://login.microsoftonline.com/{Tenant}/v2.0", Consumers, []));
        Assert.False(IssuerRules.IsValid($"https://sts.windows.net/{Tenant}/", Tenant, []));
        Assert.False(IssuerRules.IsValid("https://evil.example.com/v2.0", null, []));
    }

    [Fact]
    public void Allowed_tenants_restrict_issuers()
    {
        Assert.True(IssuerRules.IsValid($"https://login.microsoftonline.com/{Tenant}/v2.0", Tenant, [Tenant]));
        Assert.False(IssuerRules.IsValid($"https://login.microsoftonline.com/{Consumers}/v2.0", Consumers, [Tenant]));
    }

    [Fact]
    public void Scope_claim_must_contain_the_api_scope()
    {
        var withScope = new ClaimsIdentity([new Claim("scp", "openid Lists.ReadWrite")]);
        var without = new ClaimsIdentity([new Claim("scp", "User.Read")]);
        Assert.True(EntraTokenValidator.HasScope(withScope, "Lists.ReadWrite"));
        Assert.False(EntraTokenValidator.HasScope(without, "Lists.ReadWrite"));
        Assert.False(EntraTokenValidator.HasScope(new ClaimsIdentity(), "Lists.ReadWrite"));
    }

    [Fact]
    public void User_comes_from_v2_claims()
    {
        var id = new ClaimsIdentity([
            new Claim("oid", "abc"), new Claim("preferred_username", "maya@example.com"),
            new Claim("name", "Maya"), new Claim("tid", Tenant),
        ]);
        Assert.Equal(new UserInfo("abc", "maya@example.com", "Maya", Tenant), UserInfo.FromClaims(id));
    }

    [Theory]
    [InlineData("Pâtes", "pates")]
    [InlineData("  Huile  d’olive ", "huile d'olive")]
    [InlineData("Lait demi-écrémé", "lait demi ecreme")]
    public void Names_are_normalised(string input, string expected) => Assert.Equal(expected, Text.Normalize(input));
}

namespace ShoppingList.Api;

/// <summary>Configuration read from app settings / environment variables.</summary>
public sealed class AppOptions
{
    public string CosmosEndpoint { get; init; } = "";
    /// <summary>Only for the local emulator. In Azure the Function uses its managed identity.</summary>
    public string? CosmosKey { get; init; }
    public string CosmosDatabase { get; init; } = "shoppinglist";

    public string StorageBlobEndpoint { get; init; } = "";
    public string ImagesContainer { get; init; } = "images";

    public string AuthClientId { get; init; } = "";
    public string AuthAuthority { get; init; } = "https://login.microsoftonline.com/common/v2.0";
    public string AuthScope { get; init; } = "Lists.ReadWrite";
    /// <summary>Comma separated tenant ids allowed to sign in. Empty = any tenant and personal accounts.</summary>
    public IReadOnlyList<string> AuthAllowedTenants { get; init; } = [];
    /// <summary>Comma separated emails that always have access (bootstrap of the household).</summary>
    public IReadOnlyList<string> AllowedUsers { get; init; } = [];

    public string? OpenAiEndpoint { get; init; }
    public string OpenAiDeployment { get; init; } = "gpt-5-nano";

    public static AppOptions FromEnvironment(Func<string, string?> get) => new()
    {
        CosmosEndpoint = get("COSMOS_ENDPOINT") ?? "",
        CosmosKey = NullIfEmpty(get("COSMOS_KEY")),
        CosmosDatabase = NullIfEmpty(get("COSMOS_DATABASE")) ?? "shoppinglist",
        StorageBlobEndpoint = get("STORAGE_BLOB_ENDPOINT") ?? "",
        ImagesContainer = NullIfEmpty(get("IMAGES_CONTAINER")) ?? "images",
        AuthClientId = get("AUTH_CLIENT_ID") ?? "",
        AuthAuthority = (NullIfEmpty(get("AUTH_AUTHORITY")) ?? "https://login.microsoftonline.com/common/v2.0").TrimEnd('/'),
        AuthScope = NullIfEmpty(get("AUTH_SCOPE")) ?? "Lists.ReadWrite",
        AuthAllowedTenants = Split(get("AUTH_ALLOWED_TENANTS")),
        AllowedUsers = Split(get("ALLOWED_USERS")),
        OpenAiEndpoint = NullIfEmpty(get("OPENAI_ENDPOINT")),
        OpenAiDeployment = NullIfEmpty(get("OPENAI_DEPLOYMENT")) ?? "gpt-5-nano",
    };

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static IReadOnlyList<string> Split(string? s) =>
        (s ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

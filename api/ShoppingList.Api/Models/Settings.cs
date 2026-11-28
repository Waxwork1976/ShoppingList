using System.Text.Json.Serialization;

namespace ShoppingList.Api.Models;

/// <summary>Application-wide settings, one document with id "app" in the <c>settings</c> container.</summary>
public sealed class AppSettings
{
    public const string DocId = "app";

    [JsonPropertyName("id")] public string Id { get; set; } = DocId;
    [JsonPropertyName("locale")] public string Locale { get; set; } = "fr";
    [JsonPropertyName("currency")] public string Currency { get; set; } = "EUR";
    [JsonPropertyName("defaultListId")] public string? DefaultListId { get; set; }
    [JsonPropertyName("household")] public List<HouseholdMember> Household { get; set; } = [];
    [JsonPropertyName("promo")] public PromoSource Promo { get; set; } = new();
    /// <summary>CSS colour tokens that override the default theme, e.g. { "accent": "#2bb3c9" }.</summary>
    [JsonPropertyName("theme")] public Dictionary<string, string> Theme { get; set; } = [];
    /// <summary>Restock quantity = max(1, min * factor - stock).</summary>
    [JsonPropertyName("restockFactor")] public decimal RestockFactor { get; set; } = 2;
    [JsonPropertyName("_etag")] public string? ETag { get; set; }
}

public sealed class HouseholdMember
{
    [JsonPropertyName("email")] public string Email { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    /// <summary>"prepare", "shop" or "both". Only used to pick the default screen.</summary>
    [JsonPropertyName("role")] public string Role { get; set; } = "both";
}

public sealed class PromoSource
{
    [JsonPropertyName("storeUrl")] public string? StoreUrl { get; set; }
    [JsonPropertyName("storeName")] public string? StoreName { get; set; }
    [JsonPropertyName("lastReadAt")] public DateTimeOffset? LastReadAt { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "none";
    [JsonPropertyName("error")] public string? Error { get; set; }
}

public sealed class Me
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("email")] public string Email { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
}

public sealed class Bootstrap
{
    [JsonPropertyName("me")] public Me Me { get; set; } = new();
    [JsonPropertyName("settings")] public AppSettings Settings { get; set; } = new();
    [JsonPropertyName("catalog")] public CatalogSnapshot Catalog { get; set; } = new();
    [JsonPropertyName("lists")] public List<ShoppingListDoc> Lists { get; set; } = [];
}

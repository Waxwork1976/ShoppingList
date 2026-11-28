using System.Text.Json.Serialization;

namespace ShoppingList.Api.Models;

/// <summary>Latest promotions read from the store page. One document "current" in the <c>promos</c> container.</summary>
public sealed class PromoSnapshot
{
    public const string DocId = "current";

    [JsonPropertyName("id")] public string Id { get; set; } = DocId;
    [JsonPropertyName("storeUrl")] public string StoreUrl { get; set; } = "";
    [JsonPropertyName("readAt")] public DateTimeOffset ReadAt { get; set; }
    [JsonPropertyName("deals")] public List<PromoDeal> Deals { get; set; } = [];
}

public sealed class PromoDeal
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    /// <summary>The offer as shown by the store: "-34%", "2+1", "2e à -50%".</summary>
    [JsonPropertyName("deal")] public string Deal { get; set; } = "";
    [JsonPropertyName("price")] public string? Price { get; set; }
    [JsonPropertyName("oldPrice")] public string? OldPrice { get; set; }
    [JsonPropertyName("until")] public string? Until { get; set; }
    /// <summary>Product name from our catalog that the model matched, if any.</summary>
    [JsonPropertyName("matchedProduct")] public string? MatchedProduct { get; set; }
    [JsonPropertyName("productId")] public string? ProductId { get; set; }
}

public sealed class RankedDeal
{
    [JsonPropertyName("deal")] public PromoDeal Deal { get; set; } = new();
    /// <summary>Why it is relevant: "onList", "lowStock", "starred", "known".</summary>
    [JsonPropertyName("reasons")] public List<string> Reasons { get; set; } = [];
    [JsonPropertyName("score")] public int Score { get; set; }
}

public sealed class PromoView
{
    [JsonPropertyName("source")] public PromoSource Source { get; set; } = new();
    [JsonPropertyName("readAt")] public DateTimeOffset? ReadAt { get; set; }
    [JsonPropertyName("deals")] public List<RankedDeal> Deals { get; set; } = [];
}

public sealed record AnalyseRequest(string Url, string? StoreName);
public sealed record UploadUrlRequest(string FileName, string ContentType);
public sealed record UploadUrlResponse(string UploadUrl, string BlobUrl, DateTimeOffset ExpiresAt);
public sealed record ImportImageRequest(string Url);
public sealed record ImportImageResponse(string BlobUrl);
public sealed record StockRequest(decimal? Stock, decimal? Min, bool? Tracked);

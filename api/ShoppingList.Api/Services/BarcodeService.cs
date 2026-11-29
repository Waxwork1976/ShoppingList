using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using ShoppingList.Api.Logic;
using ShoppingList.Api.Models;

namespace ShoppingList.Api.Services;

/// <summary>What a scanned barcode is: a product of the household's catalog, or a suggestion to create one.</summary>
public sealed class BarcodeLookup
{
    [JsonPropertyName("code")] public string Code { get; set; } = "";
    /// <summary>The catalog product carrying this barcode, when there is one.</summary>
    [JsonPropertyName("product")] public Product? Product { get; set; }
    /// <summary>From Open Food Facts when the code is not in the catalog yet (may be null: unknown code).</summary>
    [JsonPropertyName("suggestion")] public BarcodeSuggestion? Suggestion { get; set; }
}

public sealed class BarcodeSuggestion
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("brand")] public string? Brand { get; set; }
    /// <summary>What the product is, e.g. "Bière blonde": helps spot a product already in the catalog under a generic name.</summary>
    [JsonPropertyName("genericName")] public string? GenericName { get; set; }
    /// <summary>Categories as written on the database, e.g. "Boissons, Boissons alcoolisées, Bières".</summary>
    [JsonPropertyName("categories")] public string? Categories { get; set; }
    [JsonPropertyName("imageUrl")] public string? ImageUrl { get; set; }
    [JsonPropertyName("source")] public string Source { get; set; } = "Open Food Facts";
}

/// <summary>
/// Barcode lookup. The catalog is searched first; unknown codes are looked up on Open Food Facts
/// (free, open product database). Only the barcode number is sent there.
/// </summary>
public sealed class BarcodeService(CatalogService catalog, IHttpClientFactory httpFactory, ILogger<BarcodeService> log)
{
    public const string HttpClientName = "open-food-facts";

    public async Task<BarcodeLookup> LookupAsync(string code, CancellationToken ct = default)
    {
        code = (code ?? "").Trim();
        Validation.Require(Validation.IsBarcode(code), "barcode_invalid", "A barcode is 6 to 14 digits.");
        var snapshot = await catalog.GetSnapshotAsync(ct);
        var product = snapshot.Products.FirstOrDefault(p => !p.Archived && (p.Barcodes?.Contains(code) ?? false))
            ?? snapshot.Products.FirstOrDefault(p => (p.Barcodes?.Contains(code) ?? false));
        if (product is not null) return new BarcodeLookup { Code = code, Product = product };
        return new BarcodeLookup { Code = code, Suggestion = await OpenFoodFactsAsync(code, ct) };
    }

    /// <summary>
    /// The Open Food Facts family: same free API, one database per kind of product. Asked together;
    /// the first one in this order that knows the code wins (food first, as most scans are food).
    /// </summary>
    public static readonly (string Host, string Source)[] Databases =
    [
        ("world.openfoodfacts.org", "Open Food Facts"),
        ("world.openbeautyfacts.org", "Open Beauty Facts"),
        ("world.openpetfoodfacts.org", "Open Pet Food Facts"),
        ("world.openproductsfacts.org", "Open Products Facts"),
    ];

    private async Task<BarcodeSuggestion?> OpenFoodFactsAsync(string code, CancellationToken ct)
    {
        var answers = await Task.WhenAll(Databases.Select(db => AskAsync(db.Host, db.Source, code, ct)));
        return answers.FirstOrDefault(a => a is not null);
    }

    private async Task<BarcodeSuggestion?> AskAsync(string host, string source, string code, CancellationToken ct)
    {
        try
        {
            var http = httpFactory.CreateClient(HttpClientName);
            using var res = await http.GetAsync(
                $"https://{host}/api/v2/product/{code}.json?fields=product_name_fr,product_name,generic_name_fr,generic_name,categories,brands,image_front_small_url", ct);
            if (!res.IsSuccessStatusCode) return null;
            using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            if (!doc.RootElement.TryGetProperty("product", out var p)) return null;
            string? Field(string name) => p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString()) ? v.GetString()!.Trim() : null;

            var name = Field("product_name_fr") ?? Field("product_name") ?? Field("generic_name_fr");
            if (name is null) return null;
            var brand = Field("brands")?.Split(',')[0].Trim();
            var image = Field("image_front_small_url");
            return new BarcodeSuggestion
            {
                Name = name.Length > 120 ? name[..120] : name,
                Brand = brand,
                GenericName = Field("generic_name_fr") ?? Field("generic_name"),
                Categories = Field("categories") is { } cats && cats.Length > 300 ? cats[..300] : Field("categories"),
                ImageUrl = ImageService.IsImportable(image) ? image : null,
                Source = source,
            };
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            log.LogInformation(e, "Barcode lookup on {Source} failed", source);
            return null; // the person types the name instead
        }
    }
}

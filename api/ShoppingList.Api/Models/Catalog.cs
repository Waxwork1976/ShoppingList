using System.Text.Json.Serialization;

namespace ShoppingList.Api.Models;

/// <summary>Kinds of configurable reference data stored in the <c>catalog</c> container.</summary>
public static class CatalogKinds
{
    public const string Category = "category";
    public const string Product = "product";
    public const string Unit = "unit";
    public const string Template = "template";

    public static readonly IReadOnlyList<string> All = [Category, Product, Unit, Template];

    public static bool IsValid(string? kind) => kind is not null && All.Contains(kind);
}

public abstract class CatalogDoc
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("kind")] public abstract string Kind { get; }
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    /// <summary>Optional names per language code, e.g. { "en": "Pasta" }.</summary>
    [JsonPropertyName("translations")] public Dictionary<string, string>? Translations { get; set; }
    [JsonPropertyName("order")] public int Order { get; set; }
    [JsonPropertyName("_etag")] public string? ETag { get; set; }
}

/// <summary>A store section ("rayon"). <see cref="CatalogDoc.Order"/> is the walking order in the store.</summary>
public sealed class Category : CatalogDoc
{
    public override string Kind => CatalogKinds.Category;
    [JsonPropertyName("icon")] public string? Icon { get; set; }
}

public sealed class Unit : CatalogDoc
{
    public override string Kind => CatalogKinds.Unit;
    [JsonPropertyName("abbreviation")] public string Abbreviation { get; set; } = "";
    [JsonPropertyName("step")] public decimal Step { get; set; } = 1;
}

public sealed class Product : CatalogDoc
{
    public override string Kind => CatalogKinds.Product;
    [JsonPropertyName("categoryId")] public string CategoryId { get; set; } = "";
    [JsonPropertyName("unitId")] public string? UnitId { get; set; }
    [JsonPropertyName("defaultQuantity")] public decimal DefaultQuantity { get; set; } = 1;
    [JsonPropertyName("imageUrl")] public string? ImageUrl { get; set; }
    [JsonPropertyName("starred")] public bool Starred { get; set; }
    [JsonPropertyName("archived")] public bool Archived { get; set; }

    /// <summary>When true the product appears in the inventory ("Inventaire"). On by default.</summary>
    [JsonPropertyName("tracked")] public bool Tracked { get; set; } = true;
    [JsonPropertyName("stock")] public decimal Stock { get; set; }
    [JsonPropertyName("min")] public decimal Min { get; set; }
    /// <summary>EAN/UPC codes printed on the packaging; scanning one finds this product.</summary>
    [JsonPropertyName("barcodes")] public List<string> Barcodes { get; set; } = [];
}

/// <summary>A favourite list ("Semaine", "Apéro") added to the current list in one tap.</summary>
public sealed class Template : CatalogDoc
{
    public override string Kind => CatalogKinds.Template;
    [JsonPropertyName("lines")] public List<TemplateLine> Lines { get; set; } = [];
}

public sealed class TemplateLine
{
    [JsonPropertyName("productId")] public string ProductId { get; set; } = "";
    [JsonPropertyName("quantity")] public decimal Quantity { get; set; } = 1;
}

public sealed class CatalogSnapshot
{
    [JsonPropertyName("categories")] public List<Category> Categories { get; set; } = [];
    [JsonPropertyName("products")] public List<Product> Products { get; set; } = [];
    [JsonPropertyName("units")] public List<Unit> Units { get; set; } = [];
    [JsonPropertyName("templates")] public List<Template> Templates { get; set; } = [];
}

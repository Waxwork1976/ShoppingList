using ShoppingList.Api.Models;

namespace ShoppingList.Api.Logic;

public static class Validation
{
    public static void Catalog(CatalogDoc doc, CatalogSnapshot? catalog = null)
    {
        Require(!string.IsNullOrWhiteSpace(doc.Name), "name_required", "Name is required.");
        Require(doc.Name.Length <= 120, "name_too_long", "Name is limited to 120 characters.");
        doc.Name = doc.Name.Trim();
        switch (doc)
        {
            case Product p:
                Require(!string.IsNullOrWhiteSpace(p.CategoryId), "category_required", "A product needs a category.");
                if (catalog is not null)
                {
                    Require(catalog.Categories.Any(c => c.Id == p.CategoryId), "category_unknown", "Unknown category.");
                    Require(p.UnitId is null || catalog.Units.Any(u => u.Id == p.UnitId), "unit_unknown", "Unknown unit.");
                }
                Require(p.Stock >= 0 && p.Min >= 0, "stock_negative", "Stock and minimum cannot be negative.");
                Require(p.DefaultQuantity > 0, "quantity_invalid", "Default quantity must be positive.");
                p.Barcodes = (p.Barcodes ?? []).Select(b => b.Trim()).Where(b => b.Length > 0).Distinct().ToList();
                Require(p.Barcodes.Count <= 20 && p.Barcodes.All(IsBarcode), "barcode_invalid", "A barcode is 6 to 14 digits.");
                if (catalog is not null)
                {
                    var other = catalog.Products.FirstOrDefault(x => x.Id != p.Id && !x.Archived && (x.Barcodes ?? []).Intersect(p.Barcodes).Any());
                    Require(other is null, "barcode_taken", $"This barcode already belongs to \"{other?.Name}\".");
                }
                break;
            case Template t:
                Require(t.Lines.All(l => l.Quantity > 0), "quantity_invalid", "Quantities must be positive.");
                if (catalog is not null)
                    Require(t.Lines.All(l => catalog.Products.Any(p => p.Id == l.ProductId)), "product_unknown", "Unknown product in favourite list.");
                break;
            case Unit u:
                Require(u.Step > 0, "step_invalid", "Step must be positive.");
                break;
        }
    }

    public static void Settings(AppSettings s)
    {
        Require(s.Household.All(m => m.Email.Contains('@')), "email_invalid", "Every household member needs an email address.");
        Require(s.RestockFactor is >= 1 and <= 10, "factor_invalid", "Restock factor must be between 1 and 10.");
        if (!string.IsNullOrWhiteSpace(s.Promo.StoreUrl)) Url(s.Promo.StoreUrl);
        foreach (var (key, value) in s.Theme)
            Require(System.Text.RegularExpressions.Regex.IsMatch(key, "^[a-z0-9-]{1,40}$") &&
                    System.Text.RegularExpressions.Regex.IsMatch(value, "^#[0-9a-fA-F]{3,8}$"),
                "theme_invalid", "Theme values must be hex colours.");
    }

    public static Uri Url(string url)
    {
        Require(Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp),
            "url_invalid", "The address must start with http:// or https://.");
        Require(!uri!.IsLoopback && uri.HostNameType == UriHostNameType.Dns, "url_invalid", "The address must be a public website.");
        return uri;
    }

    /// <summary>EAN-8, EAN-13, UPC-A/E, GTIN-14 and in-store codes: digits only, 6 to 14 of them.</summary>
    public static bool IsBarcode(string? code) =>
        code is { Length: >= 6 and <= 14 } && code.All(char.IsAsciiDigit);

    public static void Require(bool condition, string code, string message)
    {
        if (!condition) throw new ApiException(400, code, message);
    }
}

public sealed class ApiException(int status, string code, string message, object? details = null) : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public object? Details { get; } = details;
}

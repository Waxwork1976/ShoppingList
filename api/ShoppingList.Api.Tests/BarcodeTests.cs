using ShoppingList.Api.Logic;
using ShoppingList.Api.Models;
using Xunit;

namespace ShoppingList.Api.Tests;

public class BarcodeTests
{
    [Theory]
    [InlineData("7610200337983", true)]  // EAN-13
    [InlineData("96385074", true)]       // EAN-8
    [InlineData("012345678905", true)]   // UPC-A
    [InlineData("12345", false)]         // too short
    [InlineData("761020033798X", false)] // not digits
    [InlineData("123456789012345", false)]
    public void Barcodes_are_6_to_14_digits(string code, bool ok) => Assert.Equal(ok, Validation.IsBarcode(code));

    [Theory]
    [InlineData("https://images.openfoodfacts.org/images/products/761/020/033/7983/front_fr.4.200.jpg", true)]
    [InlineData("https://static.openfoodfacts.org/images/x.jpg", true)]
    [InlineData("https://images.openbeautyfacts.org/images/products/x.jpg", true)]
    [InlineData("https://images.openpetfoodfacts.org/images/products/x.jpg", true)]
    [InlineData("https://images.openproductsfacts.org/images/products/x.jpg", true)]
    [InlineData("https://images.openfoodfacts.net/x.jpg", false)]          // not one of the hosts
    [InlineData("http://images.openfoodfacts.org/images/x.jpg", false)]      // not https
    [InlineData("https://images.openfoodfacts.org:8443/x.jpg", false)]       // other port
    [InlineData("https://images.openfoodfacts.org.evil.example/x.jpg", false)]
    [InlineData("https://169.254.169.254/metadata", false)]
    [InlineData("not a url", false)]
    public void Only_open_food_facts_photos_can_be_imported(string url, bool ok) =>
        Assert.Equal(ok, ShoppingList.Api.Services.ImageService.IsImportable(url));

    private static CatalogSnapshot Catalog(params Product[] products) => new()
    {
        Categories = [new Category { Id = "dairy", Name = "Crèmerie" }],
        Products = products.ToList(),
    };

    [Fact]
    public void Barcodes_are_trimmed_and_deduplicated()
    {
        var p = new Product { Id = "milk", Name = "Lait", CategoryId = "dairy", Barcodes = [" 7610200337983", "7610200337983", ""] };
        Validation.Catalog(p, Catalog(p));
        Assert.Equal(["7610200337983"], p.Barcodes);
    }

    [Fact]
    public void A_barcode_belongs_to_one_product_only()
    {
        var milk = new Product { Id = "milk", Name = "Lait", CategoryId = "dairy", Barcodes = ["7610200337983"] };
        var cream = new Product { Id = "cream", Name = "Crème", CategoryId = "dairy", Barcodes = ["7610200337983"] };
        var e = Assert.Throws<ApiException>(() => Validation.Catalog(cream, Catalog(milk, cream)));
        Assert.Equal("barcode_taken", e.Code);
    }

    [Fact]
    public void An_archived_product_frees_its_barcode()
    {
        var old = new Product { Id = "old", Name = "Ancien lait", CategoryId = "dairy", Archived = true, Barcodes = ["7610200337983"] };
        var milk = new Product { Id = "milk", Name = "Lait", CategoryId = "dairy", Barcodes = ["7610200337983"] };
        Validation.Catalog(milk, Catalog(old, milk));
    }
}

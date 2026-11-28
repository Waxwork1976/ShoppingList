using System.Net;
using ShoppingList.Api.Logic;
using ShoppingList.Api.Models;
using ShoppingList.Api.Services;

namespace ShoppingList.Api.Tests;

public class PromoTests
{
    private static readonly List<Product> Products =
    [
        new() { Id = "pates", Name = "Pâtes", Tracked = true, Stock = 3, Min = 2 },
        new() { Id = "cafe", Name = "Café moulu", Tracked = true, Stock = 0, Min = 1 },
        new() { Id = "biere", Name = "Bière blonde", Starred = true },
        new() { Id = "beurre", Name = "Beurre doux" },
    ];

    [Fact]
    public void Deals_on_the_list_then_low_stock_then_favourites_come_first()
    {
        var deals = new List<PromoDeal>
        {
            new() { Name = "Chocolat noir 70 %", Deal = "-30%" },
            new() { Name = "Bière blonde 12×25 cl", Deal = "2e à -50%", MatchedProduct = "Bière blonde" },
            new() { Name = "Café moulu Arabica 250 g", Deal = "2+1", MatchedProduct = "Café moulu" },
            new() { Name = "Pâtes Barilla 500 g", Deal = "-34%" },
        };

        var ranked = PromoRanking.Rank(deals, Products, new HashSet<string> { "pates" });

        Assert.Equal(["Pâtes Barilla 500 g", "Café moulu Arabica 250 g", "Bière blonde 12×25 cl", "Chocolat noir 70 %"],
            ranked.Select(r => r.Deal.Name));
        Assert.Equal(["onList"], ranked[0].Reasons);
        Assert.Equal(["lowStock"], ranked[1].Reasons);
        Assert.Empty(ranked[3].Reasons);
        Assert.Equal("pates", ranked[0].Deal.ProductId);
    }

    [Fact]
    public void Name_matching_ignores_accents_and_case()
    {
        Assert.Equal("beurre", PromoRanking.Match(new PromoDeal { Name = "BEURRE DOUX 250 g" }, Products)?.Id);
        Assert.Null(PromoRanking.Match(new PromoDeal { Name = "Jambon blanc ×4" }, Products));
    }

    [Fact]
    public void Model_output_is_cleaned_and_unknown_matches_dropped()
    {
        const string json = """
            {"deals":[
              {"name":" Pâtes Barilla 500 g ","deal":"-34%","price":"0,99 €","oldPrice":"1,49 €","until":"2 déc.","matchedProduct":"pates"},
              {"name":"Lingettes","deal":"2+1","price":null,"oldPrice":null,"until":null,"matchedProduct":"Lingettes magiques"},
              {"name":"","deal":"-10%","price":null,"oldPrice":null,"until":null,"matchedProduct":null}
            ]}
            """;
        var deals = OpenAiPromoExtractor.Parse(json, Products.Select(p => p.Name).ToList());
        Assert.Equal(2, deals.Count);
        Assert.Equal("Pâtes Barilla 500 g", deals[0].Name);
        Assert.Equal("Pâtes", deals[0].MatchedProduct);
        Assert.Null(deals[1].MatchedProduct);
    }

    [Fact]
    public void Page_text_keeps_visible_text_and_product_json_ld()
    {
        const string html = """
            <html><head><title>x</title><style>.a{}</style></head><body>
            <script>var tracking = 1;</script>
            <script type="application/ld+json">{"@type":"Product","name":"Lessive","offers":{"@type":"Offer","price":"7.19"}}</script>
            <div class="promo"><h3>Lessive liquide</h3><p>-40% &amp; plus</p><img src="x.png" alt="Lessive 40 lavages"></div>
            </body></html>
            """;
        var text = HtmlText.Extract(html);
        Assert.Contains("\"price\":\"7.19\"", text);
        Assert.Contains("Lessive liquide", text);
        Assert.Contains("-40% & plus", text);
        Assert.Contains("Lessive 40 lavages", text);
        Assert.DoesNotContain("tracking", text);
        Assert.DoesNotContain(".a{}", text);
    }

    [Theory]
    [InlineData("10.0.0.4", true)]
    [InlineData("192.168.1.1", true)]
    [InlineData("169.254.169.254", true)]
    [InlineData("172.20.0.1", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("8.8.8.8", false)]
    [InlineData("2a00:1450:4007::1", false)]
    public void Private_addresses_are_refused(string ip, bool isPrivate) =>
        Assert.Equal(isPrivate, PromoService.IsPrivate(IPAddress.Parse(ip)));

    [Theory]
    [InlineData("https://www.monmagasin.fr/promotions", true)]
    [InlineData("ftp://example.com", false)]
    [InlineData("https://10.0.0.1/", false)]
    [InlineData("http://localhost:7071/", false)]
    [InlineData("pas une adresse", false)]
    public void Store_address_validation(string url, bool ok)
    {
        if (ok) Validation.Url(url);
        else Assert.Throws<ApiException>(() => Validation.Url(url));
    }
}

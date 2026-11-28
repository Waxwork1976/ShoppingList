using ShoppingList.Api.Models;

namespace ShoppingList.Api.Logic;

/// <summary>Links deals to catalog products and orders them: on the list, low stock and favourites come first.</summary>
public static class PromoRanking
{
    public const string OnList = "onList";
    public const string LowStock = "lowStock";
    public const string Starred = "starred";
    public const string Known = "known";

    /// <summary>Finds the product a deal is about: the model's match first, then a name containment check.</summary>
    public static Product? Match(PromoDeal deal, IReadOnlyList<Product> products)
    {
        var active = products.Where(p => !p.Archived).ToList();
        if (!string.IsNullOrWhiteSpace(deal.MatchedProduct))
        {
            var key = Text.Normalize(deal.MatchedProduct);
            var exact = active.FirstOrDefault(p => Text.Normalize(p.Name) == key);
            if (exact is not null) return exact;
        }
        var dealName = " " + Text.Normalize(deal.Name) + " ";
        return active
            .Where(p => Text.Normalize(p.Name).Length >= 3 && dealName.Contains(" " + Text.Normalize(p.Name) + " ", StringComparison.Ordinal))
            .OrderByDescending(p => p.Name.Length)
            .FirstOrDefault();
    }

    public static List<RankedDeal> Rank(IEnumerable<PromoDeal> deals, IReadOnlyList<Product> products, ISet<string> productIdsOnList)
    {
        var ranked = new List<RankedDeal>();
        foreach (var deal in deals)
        {
            var product = deal.ProductId is not null
                ? products.FirstOrDefault(p => p.Id == deal.ProductId) ?? Match(deal, products)
                : Match(deal, products);
            deal.ProductId = product?.Id;
            var r = new RankedDeal { Deal = deal };
            if (product is not null)
            {
                if (productIdsOnList.Contains(product.Id)) { r.Reasons.Add(OnList); r.Score += 30; }
                if (ListRules.IsLow(product)) { r.Reasons.Add(LowStock); r.Score += 20; }
                if (product.Starred) { r.Reasons.Add(Starred); r.Score += 10; }
                if (r.Reasons.Count == 0) { r.Reasons.Add(Known); r.Score += 1; }
            }
            ranked.Add(r);
        }
        return ranked
            .Select((r, index) => (r, index))
            .OrderByDescending(x => x.r.Score)
            .ThenBy(x => x.index)
            .Select(x => x.r)
            .ToList();
    }
}

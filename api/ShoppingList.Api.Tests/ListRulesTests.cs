using ShoppingList.Api.Auth;
using ShoppingList.Api.Logic;
using ShoppingList.Api.Models;

namespace ShoppingList.Api.Tests;

public class ListRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);
    private static readonly UserInfo Maya = new("oid-maya", "maya@example.com", "Maya", Guid.NewGuid().ToString());
    private static readonly UserInfo Leo = new("oid-leo", "leo@example.com", "Leo", Guid.NewGuid().ToString());

    [Fact]
    public void Lock_held_by_someone_else_blocks_until_it_expires()
    {
        var l = ListRules.NewLock(Maya, Now);
        Assert.True(ListRules.IsLockedByOther(l, Leo, Now.AddMinutes(4)));
        Assert.False(ListRules.IsLockedByOther(l, Leo, Now.AddMinutes(5)));
        Assert.False(ListRules.IsLockedByOther(l, Maya, Now.AddMinutes(1)));
        Assert.False(ListRules.IsLockedByOther(null, Leo, Now));
    }

    [Theory]
    [InlineData(true, 0, 0, false)]  // tracked, empty, no minimum: never alerts
    [InlineData(true, 0, 1, true)]   // empty with a minimum
    [InlineData(true, 1, 2, true)]   // under the minimum
    [InlineData(true, 2, 2, false)]
    [InlineData(false, 0, 1, false)] // not tracked
    public void Low_stock(bool tracked, int stock, int min, bool low) =>
        Assert.Equal(low, ListRules.IsLow(new Product { Tracked = tracked, Stock = stock, Min = min }));

    [Theory]
    [InlineData(1, 2, 3)]  // back to 2 × min
    [InlineData(0, 1, 2)]
    [InlineData(5, 1, 1)]  // never less than one
    public void Restock_quantity(int stock, int min, int expected) =>
        Assert.Equal(expected, ListRules.RestockQuantity(new Product { Stock = stock, Min = min }, 2));

    [Fact]
    public void Adding_the_same_product_merges_quantities_and_resets_shop_state()
    {
        var items = new List<ListItemDoc>();
        var first = ListRules.AddOrMerge(items, "l1", "p1", 2, Now);
        first.Done = true;
        var second = ListRules.AddOrMerge(items, "l1", "p1", 1, Now);
        Assert.Same(first, second);
        Assert.Single(items);
        Assert.Equal(3, second.Quantity);
        Assert.False(second.Done);
    }

    [Fact]
    public void Done_and_missing_are_exclusive()
    {
        var item = new ListItemDoc();
        ListRules.ToggleDone(item);
        Assert.True(item.Done);
        ListRules.ToggleMissing(item);
        Assert.True(item.Missing);
        Assert.False(item.Done);
    }

    [Fact]
    public void Finishing_moves_bought_items_to_stock_and_keeps_missing_ones()
    {
        var pasta = new Product { Id = "pasta", Tracked = true, Stock = 1, Min = 2 };
        var bread = new Product { Id = "bread", Tracked = false };
        var products = new Dictionary<string, Product> { ["pasta"] = pasta, ["bread"] = bread };
        var items = new List<ListItemDoc>
        {
            new() { Id = "a", ProductId = "pasta", Quantity = 3, Done = true },
            new() { Id = "b", ProductId = "bread", Quantity = 1, Done = true },
            new() { Id = "c", ProductId = "bread", Quantity = 1, Missing = true },
            new() { Id = "d", ProductId = "pasta", Quantity = 1 },
        };

        var plan = ListRules.PlanFinish(items, products);

        Assert.Equal(["a", "b"], plan.ToDelete.Select(i => i.Id));
        Assert.Equal(4, pasta.Stock);
        Assert.Equal([pasta], plan.ProductsToUpdate);
        Assert.Equal(1, plan.MissingCount);
        Assert.False(items[2].Missing);
    }

    [Fact]
    public void Archived_products_leave_the_favourite_lists()
    {
        var week = new Template { Id = "week", Name = "Semaine", Lines = [new() { ProductId = "pasta" }, new() { ProductId = "bread" }] };
        var party = new Template { Id = "party", Name = "Apéro", Lines = [new() { ProductId = "wine" }] };

        var changed = ListRules.TemplatesWithout([week, party], new HashSet<string> { "bread" });

        Assert.Equal([week], changed);
        Assert.Equal(["pasta"], week.Lines.Select(l => l.ProductId));
        Assert.Single(party.Lines);
    }
}

using ShoppingList.Api.Auth;
using ShoppingList.Api.Models;

namespace ShoppingList.Api.Logic;

/// <summary>Business rules for lists, free of storage so they can be unit tested.</summary>
public static class ListRules
{
    /// <summary>Favourite lists that contain any of these (archived) products, with those lines removed.</summary>
    public static List<Template> TemplatesWithout(IEnumerable<Template> templates, IReadOnlySet<string> productIds)
    {
        var changed = new List<Template>();
        foreach (var t in templates)
        {
            if (t.Lines.RemoveAll(l => productIds.Contains(l.ProductId)) > 0) changed.Add(t);
        }
        return changed;
    }

    public static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(5);

    public static bool IsLockedByOther(EditLock? l, UserInfo user, DateTimeOffset now) =>
        l is not null && l.ExpiresAt > now && !string.Equals(l.UserId, user.Id, StringComparison.Ordinal);

    public static EditLock NewLock(UserInfo user, DateTimeOffset now) =>
        new() { UserId = user.Id, UserName = user.Name, ExpiresAt = now + LockDuration };

    /// <summary>Stock is low when under the minimum. A minimum of 0 means "tracked, never alert".</summary>
    public static bool IsLow(Product p) => p.Tracked && p.Stock < p.Min;

    /// <summary>How many to buy so stock gets back to <c>min * factor</c>, at least one.</summary>
    public static decimal RestockQuantity(Product p, decimal factor) =>
        Math.Max(1, Math.Ceiling(p.Min * factor - p.Stock));

    public static void ToggleDone(ListItemDoc item)
    {
        item.Done = !item.Done;
        item.Missing = false;
    }

    public static void ToggleMissing(ListItemDoc item)
    {
        item.Missing = !item.Missing;
        item.Done = false;
    }

    /// <summary>Adds a quantity to the item list, merging with an existing line for the same product.</summary>
    /// <returns>The item that was created or changed.</returns>
    public static ListItemDoc AddOrMerge(List<ListItemDoc> items, string listId, string productId, decimal quantity, DateTimeOffset now)
    {
        if (quantity <= 0) quantity = 1;
        var existing = items.FirstOrDefault(i => i.ProductId == productId);
        if (existing is not null)
        {
            existing.Quantity += quantity;
            existing.Done = false;
            existing.Missing = false;
            existing.UpdatedAt = now;
            return existing;
        }
        var item = new ListItemDoc
        {
            Id = Text.NewId(), ListId = listId, ProductId = productId, Quantity = quantity, UpdatedAt = now,
        };
        items.Add(item);
        return item;
    }

    /// <summary>
    /// Ends a shopping trip: items in the basket leave the list and are added to stock of tracked products;
    /// items flagged "Introuvable" stay on the list for next time with the flag cleared.
    /// </summary>
    public static FinishPlan PlanFinish(IEnumerable<ListItemDoc> items, IReadOnlyDictionary<string, Product> products)
    {
        var plan = new FinishPlan();
        foreach (var item in items)
        {
            if (item.Done)
            {
                plan.ToDelete.Add(item);
                if (products.TryGetValue(item.ProductId, out var p) && p.Tracked)
                {
                    p.Stock += item.Quantity;
                    if (!plan.ProductsToUpdate.Contains(p)) plan.ProductsToUpdate.Add(p);
                }
            }
            else if (item.Missing)
            {
                item.Missing = false;
                plan.ToUpdate.Add(item);
                plan.MissingCount++;
            }
        }
        return plan;
    }
}

public sealed class FinishPlan
{
    public List<ListItemDoc> ToDelete { get; } = [];
    public List<ListItemDoc> ToUpdate { get; } = [];
    public List<Product> ProductsToUpdate { get; } = [];
    public int MissingCount { get; set; }
}

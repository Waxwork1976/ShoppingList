using System.Net;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Logging;
using ShoppingList.Api.Auth;
using ShoppingList.Api.Data;
using ShoppingList.Api.Logic;
using ShoppingList.Api.Models;

namespace ShoppingList.Api.Services;

public sealed class ListService(Db db, CatalogService catalog, SettingsService settings, TimeProvider clock, ILogger<ListService> log)
{
    private DateTimeOffset Now => clock.GetUtcNow();

    // ---- Lists -------------------------------------------------------------------------------

    public async Task<List<ShoppingListDoc>> GetListsAsync(CancellationToken ct = default)
    {
        var q = new QueryDefinition("SELECT * FROM c WHERE c.type = @t AND (NOT IS_DEFINED(c.archived) OR c.archived = false)")
            .WithParameter("@t", ListDocTypes.List);
        var lists = await Db.Query<ShoppingListDoc>(db.Lists, q, ct: ct);
        return lists.OrderBy(l => l.CreatedAt).ToList();
    }

    /// <summary>Returns the lists, creating the first one ("Courses") on a fresh install.</summary>
    public async Task<List<ShoppingListDoc>> EnsureListsAsync(CancellationToken ct = default)
    {
        var lists = await GetListsAsync(ct);
        if (lists.Count > 0) return lists;
        var first = await CreateListAsync("Courses", ct);
        await settings.UpdateAsync(s => s.DefaultListId ??= first.ListId, ct);
        return [first];
    }

    public async Task<ShoppingListDoc> CreateListAsync(string name, CancellationToken ct = default)
    {
        Validation.Require(!string.IsNullOrWhiteSpace(name) && name.Length <= 80, "name_invalid", "List name is required (80 characters max).");
        var id = Text.NewId();
        var list = new ShoppingListDoc { Id = id, ListId = id, Name = name.Trim(), CreatedAt = Now, UpdatedAt = Now };
        return (await db.Lists.CreateItemAsync(list, new PartitionKey(id), cancellationToken: ct)).Resource;
    }

    public async Task<ShoppingListDoc> GetListAsync(string listId, CancellationToken ct = default) =>
        await Db.ReadOrDefault<ShoppingListDoc>(db.Lists, listId, listId, ct)
        ?? throw new ApiException(404, "list_not_found", "This list does not exist.");

    public async Task<ListView> GetViewAsync(string listId, CancellationToken ct = default)
    {
        var list = await GetListAsync(listId, ct);
        var items = await GetItemsAsync(listId, ct);
        return new ListView { List = list, Items = items };
    }

    private async Task<List<ListItemDoc>> GetItemsAsync(string listId, CancellationToken ct)
    {
        var q = new QueryDefinition("SELECT * FROM c WHERE c.type = @t").WithParameter("@t", ListDocTypes.Item);
        return await Db.Query<ListItemDoc>(db.Lists, q, listId, ct);
    }

    /// <summary>
    /// Removes these (archived) products from every shopping list. Done by the server for the household,
    /// so it does not wait for the edit lock. Returns how many items were removed.
    /// </summary>
    public async Task<int> RemoveProductsAsync(IReadOnlyCollection<string> productIds, CancellationToken ct = default)
    {
        if (productIds.Count == 0) return 0;
        var q = new QueryDefinition("SELECT * FROM c WHERE c.type = @t AND ARRAY_CONTAINS(@ids, c.productId)")
            .WithParameter("@t", ListDocTypes.Item).WithParameter("@ids", productIds.ToArray());
        var items = await Db.Query<ListItemDoc>(db.Lists, q, partitionKey: null, ct);
        foreach (var i in items)
        {
            try { await db.Lists.DeleteItemAsync<ListItemDoc>(i.Id, new PartitionKey(i.ListId), cancellationToken: ct); }
            catch (CosmosException e) when (e.StatusCode == HttpStatusCode.NotFound) { /* already gone */ }
        }
        if (items.Count > 0) log.LogInformation("Removed {Count} items of archived products from the lists", items.Count);
        return items.Count;
    }

    public async Task<ShoppingListDoc> RenameAsync(string listId, string name, UserInfo user, CancellationToken ct = default)
    {
        Validation.Require(!string.IsNullOrWhiteSpace(name) && name.Length <= 80, "name_invalid", "List name is required (80 characters max).");
        var list = await EnsureWritableAsync(listId, user, ct);
        list.Name = name.Trim();
        return await SaveListAsync(list, ct);
    }

    /// <summary>Sets this list's walk order through the shop. An empty order goes back to the default rayon order.</summary>
    public async Task<ShoppingListDoc> SetAisleOrderAsync(string listId, List<string>? order, UserInfo user, CancellationToken ct = default)
    {
        var ids = (order ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()).ToList();
        Validation.Require(ids.Count <= 200 && ids.All(id => id.Length <= 64), "order_invalid", "The aisle order is too long.");
        Validation.Require(ids.Distinct(StringComparer.Ordinal).Count() == ids.Count, "order_invalid", "An aisle appears twice in the order.");
        var list = await EnsureWritableAsync(listId, user, ct);
        list.AisleOrder = ids.Count == 0 ? null : ids;
        return await SaveListAsync(list, ct);
    }

    public async Task ArchiveAsync(string listId, UserInfo user, CancellationToken ct = default)
    {
        var all = await GetListsAsync(ct);
        Validation.Require(all.Count > 1, "last_list", "Keep at least one list.");
        var list = await EnsureWritableAsync(listId, user, ct);
        list.Archived = true;
        list.Lock = null;
        await SaveListAsync(list, ct);
        var s = await settings.GetAsync(ct, fresh: true);
        if (s.DefaultListId == listId)
            await settings.UpdateAsync(x => x.DefaultListId = all.First(l => l.ListId != listId).ListId, ct);
    }

    // ---- Edit lock: one person edits a list at a time ----------------------------------------

    /// <summary>Takes or renews the edit lock. Fails with 409 when someone else holds it.</summary>
    public async Task<ShoppingListDoc> LockAsync(string listId, UserInfo user, CancellationToken ct = default)
    {
        var list = await GetListAsync(listId, ct);
        if (ListRules.IsLockedByOther(list.Lock, user, Now)) throw Locked(list.Lock!);
        list.Lock = ListRules.NewLock(user, Now);
        return await SaveListAsync(list, ct, keepUpdatedAt: true);
    }

    public async Task<ShoppingListDoc> UnlockAsync(string listId, UserInfo user, CancellationToken ct = default)
    {
        var list = await GetListAsync(listId, ct);
        if (list.Lock is not null && list.Lock.UserId == user.Id)
        {
            list.Lock = null;
            list = await SaveListAsync(list, ct, keepUpdatedAt: true);
        }
        return list;
    }

    /// <summary>Every write goes through here: it refuses when another person edits, and takes the lock otherwise.</summary>
    private async Task<ShoppingListDoc> EnsureWritableAsync(string listId, UserInfo user, CancellationToken ct)
    {
        var list = await GetListAsync(listId, ct);
        if (ListRules.IsLockedByOther(list.Lock, user, Now)) throw Locked(list.Lock!);
        list.Lock = ListRules.NewLock(user, Now);
        return list;
    }

    private static ApiException Locked(EditLock l) =>
        new(409, "locked", $"{l.UserName} is editing this list.", new { @lock = l });

    private async Task<ShoppingListDoc> SaveListAsync(ShoppingListDoc list, CancellationToken ct, bool keepUpdatedAt = false)
    {
        if (!keepUpdatedAt) list.UpdatedAt = Now;
        try
        {
            var r = await db.Lists.ReplaceItemAsync(list, list.Id, new PartitionKey(list.ListId), Db.IfMatch(list.ETag), ct);
            return r.Resource;
        }
        catch (CosmosException e) when (e.StatusCode == HttpStatusCode.PreconditionFailed)
        {
            var current = await GetListAsync(list.ListId, ct);
            if (current.Lock is not null && current.Lock.UserId != list.Lock?.UserId && current.Lock.ExpiresAt > Now)
                throw Locked(current.Lock);
            throw new ApiException(409, "conflict", "The list changed meanwhile. Reload and try again.");
        }
    }

    private async Task<ListView> TouchAndViewAsync(ShoppingListDoc list, CancellationToken ct)
    {
        var saved = await SaveListAsync(list, ct);
        return new ListView { List = saved, Items = await GetItemsAsync(list.ListId, ct) };
    }

    // ---- Items -------------------------------------------------------------------------------

    public async Task<ListView> AddItemAsync(string listId, AddItemRequest req, UserInfo user, CancellationToken ct = default)
    {
        var list = await EnsureWritableAsync(listId, user, ct);
        Product product;
        if (!string.IsNullOrWhiteSpace(req.ProductId))
        {
            product = await catalog.GetAsync<Product>(CatalogKinds.Product, req.ProductId, ct)
                ?? throw new ApiException(400, "product_unknown", "Unknown product.");
        }
        else
        {
            Validation.Require(!string.IsNullOrWhiteSpace(req.Name) && req.Name.Length <= 120, "name_required", "Give a product or a name.");
            product = await catalog.FindOrCreateProductAsync(req.Name!, req.CategoryId, ct);
        }

        var items = await GetItemsAsync(listId, ct);
        var item = ListRules.AddOrMerge(items, listId, product.Id, req.Quantity ?? product.DefaultQuantity, Now);
        if (req.Note is not null) item.Note = req.Note;
        await db.Lists.UpsertItemAsync(item, new PartitionKey(listId), cancellationToken: ct);
        return await TouchAndViewAsync(list, ct);
    }

    public async Task<ListView> UpdateItemAsync(string listId, string itemId, UpdateItemRequest req, UserInfo user, CancellationToken ct = default)
    {
        var list = await EnsureWritableAsync(listId, user, ct);
        var item = await GetItemAsync(listId, itemId, ct);
        if (req.Quantity is { } q)
        {
            if (q <= 0)
            {
                await db.Lists.DeleteItemAsync<ListItemDoc>(itemId, new PartitionKey(listId), cancellationToken: ct);
                return await TouchAndViewAsync(list, ct);
            }
            item.Quantity = q;
        }
        Validation.Require(req.Note is null || req.Note.Length <= 200, "note_invalid", "The note is too long (200 characters max).");
        if (req.Note is not null) item.Note = req.Note.Length == 0 ? null : req.Note;
        if (req.Done is { } done) { item.Done = done; if (done) item.Missing = false; }
        if (req.Missing is { } missing) { item.Missing = missing; if (missing) item.Done = false; }
        item.UpdatedAt = Now;
        await db.Lists.ReplaceItemAsync(item, itemId, new PartitionKey(listId), cancellationToken: ct);
        return await TouchAndViewAsync(list, ct);
    }

    public async Task<ListView> ToggleAsync(string listId, string itemId, string what, UserInfo user, CancellationToken ct = default)
    {
        var list = await EnsureWritableAsync(listId, user, ct);
        var item = await GetItemAsync(listId, itemId, ct);
        switch (what)
        {
            case "done": ListRules.ToggleDone(item); break;
            case "missing": ListRules.ToggleMissing(item); break;
            default: throw new ApiException(400, "toggle_invalid", "Toggle 'done' or 'missing'.");
        }
        item.UpdatedAt = Now;
        await db.Lists.ReplaceItemAsync(item, itemId, new PartitionKey(listId), cancellationToken: ct);
        return await TouchAndViewAsync(list, ct);
    }

    public async Task<ListView> DeleteItemAsync(string listId, string itemId, UserInfo user, CancellationToken ct = default)
    {
        var list = await EnsureWritableAsync(listId, user, ct);
        try { await db.Lists.DeleteItemAsync<ListItemDoc>(itemId, new PartitionKey(listId), cancellationToken: ct); }
        catch (CosmosException e) when (e.StatusCode == HttpStatusCode.NotFound) { }
        return await TouchAndViewAsync(list, ct);
    }

    private async Task<ListItemDoc> GetItemAsync(string listId, string itemId, CancellationToken ct)
    {
        var item = await Db.ReadOrDefault<ListItemDoc>(db.Lists, itemId, listId, ct);
        if (item is null || item.Type != ListDocTypes.Item) throw new ApiException(404, "item_not_found", "This item is no longer on the list.");
        return item;
    }

    // ---- Bulk actions from the design --------------------------------------------------------

    /// <summary>"Ajouter à la liste" on a favourite list: adds products that are not on the list yet.</summary>
    public async Task<ListView> AddTemplateAsync(string listId, string templateId, UserInfo user, CancellationToken ct = default)
    {
        var list = await EnsureWritableAsync(listId, user, ct);
        var template = await catalog.GetAsync<Template>(CatalogKinds.Template, templateId, ct)
            ?? throw new ApiException(404, "not_found", "Unknown favourite list.");
        var items = await GetItemsAsync(listId, ct);
        foreach (var line in template.Lines.Where(l => items.All(i => i.ProductId != l.ProductId)))
        {
            var item = ListRules.AddOrMerge(items, listId, line.ProductId, line.Quantity, Now);
            await db.Lists.UpsertItemAsync(item, new PartitionKey(listId), cancellationToken: ct);
        }
        return await TouchAndViewAsync(list, ct);
    }

    /// <summary>"Tout ajouter à la liste": every low-stock product not yet on the list, with the restock quantity.</summary>
    public async Task<ListView> RestockLowAsync(string listId, UserInfo user, CancellationToken ct = default)
    {
        var list = await EnsureWritableAsync(listId, user, ct);
        var snapshot = await catalog.GetSnapshotAsync(ct);
        var factor = (await settings.GetAsync(ct)).RestockFactor;
        var items = await GetItemsAsync(listId, ct);
        foreach (var p in snapshot.Products.Where(p => !p.Archived && ListRules.IsLow(p) && items.All(i => i.ProductId != p.Id)))
        {
            var item = ListRules.AddOrMerge(items, listId, p.Id, ListRules.RestockQuantity(p, factor), Now);
            await db.Lists.UpsertItemAsync(item, new PartitionKey(listId), cancellationToken: ct);
        }
        return await TouchAndViewAsync(list, ct);
    }

    /// <summary>"Terminer les courses": bought items leave the list and go into the stock.</summary>
    public async Task<FinishResult> FinishAsync(string listId, UserInfo user, CancellationToken ct = default)
    {
        var list = await EnsureWritableAsync(listId, user, ct);
        var items = await GetItemsAsync(listId, ct);
        var snapshot = await catalog.GetSnapshotAsync(ct);
        var plan = ListRules.PlanFinish(items, snapshot.Products.ToDictionary(p => p.Id));

        foreach (var p in plan.ProductsToUpdate) { p.ETag = null; await catalog.UpsertRawAsync(p, ct); }
        foreach (var i in plan.ToUpdate) await db.Lists.ReplaceItemAsync(i, i.Id, new PartitionKey(listId), cancellationToken: ct);
        foreach (var i in plan.ToDelete) await db.Lists.DeleteItemAsync<ListItemDoc>(i.Id, new PartitionKey(listId), cancellationToken: ct);

        await RecordTripAsync(listId, user, plan, ct);

        list.Lock = null; // the trip is over, release the list
        var view = await TouchAndViewAsync(list, ct);
        return new FinishResult
        {
            Bought = plan.ToDelete.Count, Missing = plan.MissingCount, StockUpdated = plan.ProductsToUpdate.Count, View = view,
        };
    }

    /// <summary>Keeps what was bought as buying habits. Best effort: a failure here must not undo the finished trip.</summary>
    private async Task RecordTripAsync(string listId, UserInfo user, FinishPlan plan, CancellationToken ct)
    {
        if (plan.ToDelete.Count == 0) return;
        var trip = new TripDoc
        {
            Id = $"trip-{Text.NewId()}", ListId = listId, At = clock.GetUtcNow(), By = user.Name,
            Bought = plan.ToDelete.Select(i => new TripLine { ProductId = i.ProductId, Quantity = i.Quantity, Note = i.Note }).ToList(),
            Missing = plan.ToUpdate.Where(i => i.Missing).Select(i => i.ProductId).ToList(),
        };
        try { await db.Lists.CreateItemAsync(trip, new PartitionKey(listId), cancellationToken: ct); }
        catch (CosmosException e) { log.LogWarning(e, "Could not record the shopping trip on {ListId}", listId); }
    }

    /// <summary>"Prévenir": leaves a message on the list that the other members see when they open it.</summary>
    public async Task<ShoppingListDoc> NotifyAsync(string listId, string? message, UserInfo user, CancellationToken ct = default)
    {
        var list = await GetListAsync(listId, ct);
        list.Notice = new ListNotice
        {
            From = user.Name, At = Now,
            Message = string.IsNullOrWhiteSpace(message) ? "ready" : message.Trim()[..Math.Min(message.Trim().Length, 200)],
        };
        list.Lock = list.Lock?.UserId == user.Id ? null : list.Lock; // hand the list over
        return await SaveListAsync(list, ct);
    }
}

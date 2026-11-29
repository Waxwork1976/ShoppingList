using System.Reflection;
using System.Text.Json;
using Microsoft.Azure.Cosmos;
using ShoppingList.Api.Data;
using ShoppingList.Api.Logic;
using ShoppingList.Api.Models;

namespace ShoppingList.Api.Services;

public sealed class CatalogService(Db db)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    /// <summary>The list entry that leaves the meal to the shopper (same name as the website's MENU_PRODUCT_NAME).</summary>
    public const string MenuProductName = "Menu du jour";

    public static Type TypeFor(string kind) => kind switch
    {
        CatalogKinds.Category => typeof(Category),
        CatalogKinds.Product => typeof(Product),
        CatalogKinds.Unit => typeof(Unit),
        CatalogKinds.Template => typeof(Template),
        _ => throw new ApiException(404, "unknown_kind", $"Unknown catalog kind '{kind}'."),
    };

    public async Task<CatalogSnapshot> GetSnapshotAsync(CancellationToken ct = default)
    {
        var snapshot = await LoadAsync(ct);
        if (snapshot.Categories.Count == 0 && snapshot.Products.Count == 0)
        {
            await SeedAsync(ct);
            snapshot = await LoadAsync(ct);
        }
        return snapshot;
    }

    private async Task<CatalogSnapshot> LoadAsync(CancellationToken ct)
    {
        var all = new QueryDefinition("SELECT * FROM c");
        var categories = Db.Query<Category>(db.Catalog, all, CatalogKinds.Category, ct);
        var products = Db.Query<Product>(db.Catalog, all, CatalogKinds.Product, ct);
        var units = Db.Query<Unit>(db.Catalog, all, CatalogKinds.Unit, ct);
        var templates = Db.Query<Template>(db.Catalog, all, CatalogKinds.Template, ct);
        await Task.WhenAll(categories, products, units, templates);
        return new CatalogSnapshot
        {
            Categories = categories.Result.OrderBy(c => c.Order).ThenBy(c => c.Name).ToList(),
            Products = products.Result.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
            Units = units.Result.OrderBy(u => u.Order).ToList(),
            Templates = templates.Result.OrderBy(t => t.Order).ThenBy(t => t.Name).ToList(),
        };
    }

    /// <summary>Loads the default catalog (seed/catalog.json, embedded in the assembly) into an empty database.</summary>
    public async Task SeedAsync(CancellationToken ct = default)
    {
        await using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("seed.catalog.json")
            ?? throw new InvalidOperationException("Seed catalog missing from assembly.");
        var seed = await JsonSerializer.DeserializeAsync<CatalogSnapshot>(stream, Json, ct) ?? new CatalogSnapshot();
        var docs = seed.Categories.Cast<CatalogDoc>().Concat(seed.Units).Concat(seed.Products).Concat(seed.Templates);
        foreach (var doc in docs)
            await UpsertRawAsync(doc, ct);
    }

    public async Task<List<CatalogDoc>> ListAsync(string kind, CancellationToken ct = default)
    {
        var snapshot = await LoadAsync(ct);
        return kind switch
        {
            CatalogKinds.Category => snapshot.Categories.Cast<CatalogDoc>().ToList(),
            CatalogKinds.Product => snapshot.Products.Cast<CatalogDoc>().ToList(),
            CatalogKinds.Unit => snapshot.Units.Cast<CatalogDoc>().ToList(),
            CatalogKinds.Template => snapshot.Templates.Cast<CatalogDoc>().ToList(),
            _ => throw new ApiException(404, "unknown_kind", $"Unknown catalog kind '{kind}'."),
        };
    }

    public async Task<T?> GetAsync<T>(string kind, string id, CancellationToken ct = default) where T : CatalogDoc =>
        await Db.ReadOrDefault<T>(db.Catalog, id, kind, ct);

    public async Task<CatalogDoc> GetRequiredAsync(string kind, string id, CancellationToken ct = default)
    {
        var doc = kind switch
        {
            CatalogKinds.Category => (CatalogDoc?)await GetAsync<Category>(kind, id, ct),
            CatalogKinds.Product => await GetAsync<Product>(kind, id, ct),
            CatalogKinds.Unit => await GetAsync<Unit>(kind, id, ct),
            CatalogKinds.Template => await GetAsync<Template>(kind, id, ct),
            _ => throw new ApiException(404, "unknown_kind", $"Unknown catalog kind '{kind}'."),
        };
        return doc ?? throw new ApiException(404, "not_found", $"No {kind} with id '{id}'.");
    }

    public CatalogDoc Parse(string kind, string json)
    {
        try
        {
            return (CatalogDoc?)JsonSerializer.Deserialize(json, TypeFor(kind), Json)
                ?? throw new ApiException(400, "body_required", "Request body is required.");
        }
        catch (JsonException e)
        {
            throw new ApiException(400, "invalid_json", e.Message);
        }
    }

    public async Task<CatalogDoc> SaveAsync(CatalogDoc doc, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(doc.Id)) doc.Id = Text.NewId();
        var snapshot = await LoadAsync(ct);
        Validation.Catalog(doc, snapshot);
        if (doc is Product p &&
            snapshot.Products.Any(o => o.Id != p.Id && !o.Archived && Text.Normalize(o.Name) == Text.Normalize(p.Name)))
            throw new ApiException(409, "duplicate_name", "A product with this name already exists.");
        return await UpsertRawAsync(doc, ct);
    }

    /// <summary>Takes archived products out of the favourite lists (the snapshot's templates are updated too).</summary>
    public async Task<int> RemoveFromTemplatesAsync(CatalogSnapshot snapshot, IReadOnlySet<string> productIds, CancellationToken ct = default)
    {
        if (productIds.Count == 0) return 0;
        var changed = ListRules.TemplatesWithout(snapshot.Templates, productIds);
        foreach (var t in changed)
        {
            var saved = (Template)await UpsertRawAsync(t, ct);
            t.ETag = saved.ETag;
        }
        return changed.Count;
    }

    internal async Task<CatalogDoc> UpsertRawAsync(CatalogDoc doc, CancellationToken ct = default)
    {
        var options = doc.ETag is null ? null : Db.IfMatch(doc.ETag);
        try
        {
            return doc switch
            {
                Category c => (await db.Catalog.UpsertItemAsync(c, new PartitionKey(c.Kind), options, ct)).Resource,
                Product p => (await db.Catalog.UpsertItemAsync(p, new PartitionKey(p.Kind), options, ct)).Resource,
                Unit u => (await db.Catalog.UpsertItemAsync(u, new PartitionKey(u.Kind), options, ct)).Resource,
                Template t => (await db.Catalog.UpsertItemAsync(t, new PartitionKey(t.Kind), options, ct)).Resource,
                _ => throw new ArgumentOutOfRangeException(nameof(doc)),
            };
        }
        catch (CosmosException e) when (e.StatusCode == System.Net.HttpStatusCode.PreconditionFailed)
        {
            throw new ApiException(409, "conflict", "This entry was changed by someone else. Reload and try again.");
        }
    }

    /// <summary>
    /// Products are archived (they may still be referenced by lists and favourite lists);
    /// categories and units can only be deleted when unused.
    /// </summary>
    public async Task DeleteAsync(string kind, string id, CancellationToken ct = default)
    {
        var doc = await GetRequiredAsync(kind, id, ct);
        var snapshot = await LoadAsync(ct);
        switch (doc)
        {
            case Product p:
                p.Archived = true;
                p.Starred = false;
                await UpsertRawAsync(p, ct);
                await RemoveFromTemplatesAsync(snapshot, new HashSet<string> { p.Id }, ct);
                return; // its items on the shopping lists are removed by ListService.RemoveProductsAsync
            case Category when snapshot.Products.Any(p => p.CategoryId == id && !p.Archived):
                throw new ApiException(409, "category_in_use", "Move or archive the products of this category first.");
            case Unit when snapshot.Products.Any(p => p.UnitId == id && !p.Archived):
                throw new ApiException(409, "unit_in_use", "This unit is still used by products.");
        }
        await db.Catalog.DeleteItemAsync<object>(id, new PartitionKey(kind), cancellationToken: ct);
    }

    public async Task<Product> UpdateStockAsync(string id, StockRequest req, CancellationToken ct = default)
    {
        var p = await GetAsync<Product>(CatalogKinds.Product, id, ct)
            ?? throw new ApiException(404, "not_found", "Unknown product.");
        if (req.Stock is { } stock) p.Stock = Math.Max(0, stock);
        if (req.Min is { } min) p.Min = Math.Max(0, min);
        if (req.Tracked is { } tracked) p.Tracked = tracked;
        p.ETag = null; // last write wins for quick stock taps
        return (Product)await UpsertRawAsync(p, ct);
    }

    /// <summary>Finds a product by name (accent and case insensitive) or creates it in the given category.</summary>
    public async Task<Product> FindOrCreateProductAsync(string name, string? categoryId, CancellationToken ct = default)
    {
        var snapshot = await LoadAsync(ct);
        var key = Text.Normalize(name);
        var existing = snapshot.Products.FirstOrDefault(p => Text.Normalize(p.Name) == key);
        if (existing is not null)
        {
            if (existing.Archived)
            {
                existing.Archived = false;
                existing = (Product)await UpsertRawAsync(existing, ct);
            }
            return existing;
        }
        var category = snapshot.Categories.FirstOrDefault(c => c.Id == categoryId) ?? snapshot.Categories.FirstOrDefault()
            ?? throw new ApiException(400, "no_category", "Create a category first.");
        var product = new Product { Id = Text.NewId(), Name = name.Trim(), CategoryId = category.Id };
        // "Menu du jour" is a choice left to the shopper, not something kept at home.
        if (key == Text.Normalize(MenuProductName)) product.Tracked = false;
        Validation.Catalog(product, snapshot);
        return (Product)await UpsertRawAsync(product, ct);
    }
}

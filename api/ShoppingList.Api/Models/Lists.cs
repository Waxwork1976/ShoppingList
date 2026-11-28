using System.Text.Json.Serialization;

namespace ShoppingList.Api.Models;

public static class ListDocTypes
{
    public const string List = "list";
    public const string Item = "item";
    public const string Trip = "trip";
}

/// <summary>
/// One finished shopping trip ("Terminer les courses"): what was bought and what could not be found.
/// Kept in the <c>lists</c> container (partition <c>/listId</c>) as the household's buying habits.
/// </summary>
public sealed class TripDoc
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("listId")] public string ListId { get; set; } = "";
    [JsonPropertyName("type")] public string Type { get; set; } = ListDocTypes.Trip;
    [JsonPropertyName("at")] public DateTimeOffset At { get; set; }
    [JsonPropertyName("by")] public string By { get; set; } = "";
    [JsonPropertyName("bought")] public List<TripLine> Bought { get; set; } = [];
    [JsonPropertyName("missing")] public List<string> Missing { get; set; } = [];
}

public sealed class TripLine
{
    [JsonPropertyName("productId")] public string ProductId { get; set; } = "";
    [JsonPropertyName("quantity")] public decimal Quantity { get; set; }
    /// <summary>What the shopper wrote on the item, e.g. the dish chosen for "Menu du jour".</summary>
    [JsonPropertyName("note")] public string? Note { get; set; }
}

/// <summary>A shopping list. Stored in the <c>lists</c> container, partition key <c>/listId</c>, with <c>id == listId</c>.</summary>
public sealed class ShoppingListDoc
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("listId")] public string ListId { get; set; } = "";
    [JsonPropertyName("type")] public string Type { get; set; } = ListDocTypes.List;
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("createdAt")] public DateTimeOffset CreatedAt { get; set; }
    [JsonPropertyName("archived")] public bool Archived { get; set; }
    /// <summary>Only one person edits a list at a time; see <see cref="Logic.ListRules"/>.</summary>
    [JsonPropertyName("lock")] public EditLock? Lock { get; set; }
    /// <summary>Last "Prévenir" message sent to the other household members.</summary>
    [JsonPropertyName("notice")] public ListNotice? Notice { get; set; }
    /// <summary>Category ids in this shop's walk order. Null or empty = the household's default rayon order.</summary>
    [JsonPropertyName("aisleOrder")] public List<string>? AisleOrder { get; set; }
    [JsonPropertyName("updatedAt")] public DateTimeOffset UpdatedAt { get; set; }
    [JsonPropertyName("_etag")] public string? ETag { get; set; }
}

public sealed class EditLock
{
    [JsonPropertyName("userId")] public string UserId { get; set; } = "";
    [JsonPropertyName("userName")] public string UserName { get; set; } = "";
    [JsonPropertyName("expiresAt")] public DateTimeOffset ExpiresAt { get; set; }
}

public sealed class ListNotice
{
    [JsonPropertyName("from")] public string From { get; set; } = "";
    [JsonPropertyName("message")] public string Message { get; set; } = "";
    [JsonPropertyName("at")] public DateTimeOffset At { get; set; }
}

public sealed class ListItemDoc
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("listId")] public string ListId { get; set; } = "";
    [JsonPropertyName("type")] public string Type { get; set; } = ListDocTypes.Item;
    [JsonPropertyName("productId")] public string ProductId { get; set; } = "";
    [JsonPropertyName("quantity")] public decimal Quantity { get; set; } = 1;
    [JsonPropertyName("note")] public string? Note { get; set; }
    /// <summary>In the basket.</summary>
    [JsonPropertyName("done")] public bool Done { get; set; }
    /// <summary>Not found in the store ("Introuvable").</summary>
    [JsonPropertyName("missing")] public bool Missing { get; set; }
    [JsonPropertyName("updatedAt")] public DateTimeOffset UpdatedAt { get; set; }
    [JsonPropertyName("_etag")] public string? ETag { get; set; }
}

public sealed class ListView
{
    [JsonPropertyName("list")] public ShoppingListDoc List { get; set; } = new();
    [JsonPropertyName("items")] public List<ListItemDoc> Items { get; set; } = [];
}

// Request bodies
public sealed record CreateListRequest(string Name);
public sealed record RenameListRequest(string Name);
public sealed record AisleOrderRequest(List<string>? Order);
public sealed record AddItemRequest(string? ProductId, string? Name, string? CategoryId, decimal? Quantity, string? Note);
public sealed record UpdateItemRequest(decimal? Quantity, string? Note, bool? Done, bool? Missing);
public sealed record NotifyRequest(string? Message);

public sealed class FinishResult
{
    [JsonPropertyName("bought")] public int Bought { get; set; }
    [JsonPropertyName("missing")] public int Missing { get; set; }
    [JsonPropertyName("stockUpdated")] public int StockUpdated { get; set; }
    [JsonPropertyName("view")] public ListView View { get; set; } = new();
}

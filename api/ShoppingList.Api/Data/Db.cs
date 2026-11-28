using System.Net;
using Microsoft.Azure.Cosmos;

namespace ShoppingList.Api.Data;

/// <summary>Cosmos DB containers. Created by the Bicep template (see infra/main.bicep).</summary>
public sealed class Db(CosmosClient client, AppOptions options)
{
    private readonly Database _db = client.GetDatabase(options.CosmosDatabase);

    public Container Catalog => _db.GetContainer("catalog");
    public Container Lists => _db.GetContainer("lists");
    public Container Settings => _db.GetContainer("settings");
    public Container Promos => _db.GetContainer("promos");

    public static async Task<T?> ReadOrDefault<T>(Container c, string id, string partitionKey, CancellationToken ct = default) where T : class
    {
        try
        {
            var r = await c.ReadItemAsync<T>(id, new PartitionKey(partitionKey), cancellationToken: ct);
            return r.Resource;
        }
        catch (CosmosException e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public static async Task<List<T>> Query<T>(Container c, QueryDefinition q, string? partitionKey = null, CancellationToken ct = default)
    {
        var options = partitionKey is null ? null : new QueryRequestOptions { PartitionKey = new PartitionKey(partitionKey) };
        using var it = c.GetItemQueryIterator<T>(q, requestOptions: options);
        var results = new List<T>();
        while (it.HasMoreResults)
            results.AddRange(await it.ReadNextAsync(ct));
        return results;
    }

    public static ItemRequestOptions IfMatch(string? etag) => new() { IfMatchEtag = etag };
}

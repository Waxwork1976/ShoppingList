using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using ShoppingList.Api.Auth;
using ShoppingList.Api.Models;
using ShoppingList.Api.Services;

namespace ShoppingList.Api.Functions;

public sealed class MeFunctions(CatalogService catalog, ListService lists, SettingsService settings)
{
    [Function("Health")]
    public IActionResult Health([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "health")] HttpRequest req) =>
        new OkObjectResult(new { status = "ok" });

    /// <summary>Everything the app needs on start, in one call. Seeds the catalog and the first list on a fresh install.</summary>
    [Function("Bootstrap")]
    public Task<IActionResult> Bootstrap([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "bootstrap")] HttpRequest req, FunctionContext ctx) =>
        Api.Run(async () =>
        {
            var user = ctx.User();
            var snapshot = await catalog.GetSnapshotAsync(ctx.CancellationToken);
            // Products archived before this rule existed (or while a write failed) still leave the lists.
            var archived = snapshot.Products.Where(p => p.Archived).Select(p => p.Id).ToHashSet();
            if (archived.Count > 0)
            {
                await lists.RemoveProductsAsync(archived, ctx.CancellationToken);
                await catalog.RemoveFromTemplatesAsync(snapshot, archived, ctx.CancellationToken);
            }
            var all = await lists.EnsureListsAsync(ctx.CancellationToken);
            return new Bootstrap
            {
                Me = new Me { Id = user.Id, Email = user.Email, Name = user.Name },
                Settings = await settings.GetAsync(ctx.CancellationToken, fresh: true),
                Catalog = snapshot,
                Lists = all,
            };
        });

    [Function("GetSettings")]
    public Task<IActionResult> GetSettings([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "settings")] HttpRequest req, FunctionContext ctx) =>
        Api.Run(async () => await settings.GetAsync(ctx.CancellationToken, fresh: true));

    [Function("PutSettings")]
    public Task<IActionResult> PutSettings([HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "settings")] HttpRequest req, FunctionContext ctx) =>
        Api.Run(async () =>
        {
            var body = await Api.Body<AppSettings>(req);
            var user = ctx.User();
            // Never lock yourself out: the person saving stays in the household.
            if (body.Household.Count > 0 && body.Household.All(m => !string.Equals(m.Email, user.Email, StringComparison.OrdinalIgnoreCase)))
                body.Household.Add(new HouseholdMember { Email = user.Email, Name = user.Name });
            var current = await settings.GetAsync(ctx.CancellationToken, fresh: true);
            body.Promo = current.Promo; // promo status is managed by the promo endpoints
            return await settings.SaveAsync(body, ctx.CancellationToken);
        });
}

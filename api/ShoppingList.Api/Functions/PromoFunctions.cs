using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using ShoppingList.Api.Logic;
using ShoppingList.Api.Models;
using ShoppingList.Api.Services;

namespace ShoppingList.Api.Functions;

public sealed class PromoFunctions(PromoService promos, ILogger<PromoFunctions> log)
{
    [Function("PromosGet")]
    public Task<IActionResult> Get([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "promos")] HttpRequest req, FunctionContext ctx) =>
        Api.Run(async () => await promos.GetViewAsync(req.Query["listId"].FirstOrDefault(), ctx.CancellationToken));

    /// <summary>"Analyser le site": saves the promotions page address and reads it right away.</summary>
    [Function("PromosAnalyse")]
    public Task<IActionResult> Analyse([HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "promos/source")] HttpRequest req, FunctionContext ctx) =>
        Api.Run(async () => await promos.AnalyseAsync(await Api.Body<AnalyseRequest>(req), ctx.CancellationToken));

    [Function("PromosRefresh")]
    public Task<IActionResult> Refresh([HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "promos/refresh")] HttpRequest req, FunctionContext ctx) =>
        Api.Run(async () =>
        {
            await promos.RefreshAsync(ctx.CancellationToken);
            return await promos.GetViewAsync(req.Query["listId"].FirstOrDefault(), ctx.CancellationToken);
        });

    /// <summary>Rereads the promotions page every morning (PROMO_SCHEDULE, NCRONTAB in UTC; default 06:00 UTC = 07:00 in Zurich in winter).</summary>
    [Function("PromosMorning")]
    public async Task Morning([TimerTrigger("%PROMO_SCHEDULE%")] TimerInfo timer, FunctionContext ctx)
    {
        try { await promos.RefreshAsync(ctx.CancellationToken); }
        catch (ApiException e) { log.LogWarning("Morning promo read failed: {Message}", e.Message); }
    }
}

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using ShoppingList.Api.Auth;
using ShoppingList.Api.Models;
using ShoppingList.Api.Services;

namespace ShoppingList.Api.Functions;

public sealed class ListFunctions(ListService lists)
{

    [Function("ListsGet")]
    public Task<IActionResult> GetAll([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "lists")] HttpRequest req, FunctionContext ctx) =>
        Api.Run(async () => await lists.GetListsAsync(ctx.CancellationToken));

    [Function("ListsCreate")]
    public Task<IActionResult> Create([HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "lists")] HttpRequest req, FunctionContext ctx) =>
        Api.Run(async () => await lists.CreateListAsync((await Api.Body<CreateListRequest>(req)).Name, ctx.CancellationToken));

    [Function("ListGet")]
    public Task<IActionResult> Get([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "lists/{listId}")] HttpRequest req, string listId, FunctionContext ctx) =>
        Api.Run(async () => await lists.GetViewAsync(listId, ctx.CancellationToken));

    [Function("ListRename")]
    public Task<IActionResult> Rename([HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "lists/{listId}")] HttpRequest req, string listId, FunctionContext ctx) =>
        Api.Run(async () => await lists.RenameAsync(listId, (await Api.Body<RenameListRequest>(req)).Name, ctx.User(), ctx.CancellationToken));

    [Function("ListAisleOrder")]
    public Task<IActionResult> AisleOrder([HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "lists/{listId}/aisles")] HttpRequest req, string listId, FunctionContext ctx) =>
        Api.Run(async () => await lists.SetAisleOrderAsync(listId, (await Api.Body<AisleOrderRequest>(req)).Order, ctx.User(), ctx.CancellationToken));

    [Function("ListDelete")]
    public Task<IActionResult> Delete([HttpTrigger(AuthorizationLevel.Anonymous, "delete", Route = "lists/{listId}")] HttpRequest req, string listId, FunctionContext ctx) =>
        Api.Run(async () => { await lists.ArchiveAsync(listId, ctx.User(), ctx.CancellationToken); return null; });

    [Function("ListLock")]
    public Task<IActionResult> Lock([HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "lists/{listId}/lock")] HttpRequest req, string listId, FunctionContext ctx) =>
        Api.Run(async () => await lists.LockAsync(listId, ctx.User(), ctx.CancellationToken));

    [Function("ListUnlock")]
    public Task<IActionResult> Unlock([HttpTrigger(AuthorizationLevel.Anonymous, "delete", Route = "lists/{listId}/lock")] HttpRequest req, string listId, FunctionContext ctx) =>
        Api.Run(async () => await lists.UnlockAsync(listId, ctx.User(), ctx.CancellationToken));

    [Function("ItemAdd")]
    public Task<IActionResult> AddItem([HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "lists/{listId}/items")] HttpRequest req, string listId, FunctionContext ctx) =>
        Api.Run(async () => await lists.AddItemAsync(listId, await Api.Body<AddItemRequest>(req), ctx.User(), ctx.CancellationToken));

    [Function("ItemUpdate")]
    public Task<IActionResult> UpdateItem([HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "lists/{listId}/items/{itemId}")] HttpRequest req, string listId, string itemId, FunctionContext ctx) =>
        Api.Run(async () => await lists.UpdateItemAsync(listId, itemId, await Api.Body<UpdateItemRequest>(req), ctx.User(), ctx.CancellationToken));

    [Function("ItemDelete")]
    public Task<IActionResult> DeleteItem([HttpTrigger(AuthorizationLevel.Anonymous, "delete", Route = "lists/{listId}/items/{itemId}")] HttpRequest req, string listId, string itemId, FunctionContext ctx) =>
        Api.Run(async () => await lists.DeleteItemAsync(listId, itemId, ctx.User(), ctx.CancellationToken));

    [Function("ItemToggle")]
    public Task<IActionResult> Toggle([HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "lists/{listId}/items/{itemId}/toggle/{what}")] HttpRequest req, string listId, string itemId, string what, FunctionContext ctx) =>
        Api.Run(async () => await lists.ToggleAsync(listId, itemId, what, ctx.User(), ctx.CancellationToken));

    [Function("ListAddTemplate")]
    public Task<IActionResult> AddTemplate([HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "lists/{listId}/templates/{templateId}")] HttpRequest req, string listId, string templateId, FunctionContext ctx) =>
        Api.Run(async () => await lists.AddTemplateAsync(listId, templateId, ctx.User(), ctx.CancellationToken));

    [Function("ListRestockLow")]
    public Task<IActionResult> RestockLow([HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "lists/{listId}/restock-low")] HttpRequest req, string listId, FunctionContext ctx) =>
        Api.Run(async () => await lists.RestockLowAsync(listId, ctx.User(), ctx.CancellationToken));

    [Function("ListFinish")]
    public Task<IActionResult> Finish([HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "lists/{listId}/finish")] HttpRequest req, string listId, FunctionContext ctx) =>
        Api.Run(async () => await lists.FinishAsync(listId, ctx.User(), ctx.CancellationToken));

    [Function("ListNotify")]
    public Task<IActionResult> Notify([HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "lists/{listId}/notify")] HttpRequest req, string listId, FunctionContext ctx) =>
        Api.Run(async () =>
        {
            var body = req.ContentLength > 0 ? await Api.Body<NotifyRequest>(req) : new NotifyRequest(null);
            return await lists.NotifyAsync(listId, body.Message, ctx.User(), ctx.CancellationToken);
        });
}

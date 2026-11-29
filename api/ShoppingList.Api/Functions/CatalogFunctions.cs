using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using ShoppingList.Api.Logic;
using ShoppingList.Api.Models;
using ShoppingList.Api.Services;

namespace ShoppingList.Api.Functions;

/// <summary>Configurable reference data: categories (rayons), products, units and favourite lists.</summary>
public sealed class CatalogFunctions(CatalogService catalog, ImageService images, BarcodeService barcodes, ListService lists)
{
    /// <summary>A scanned barcode: the catalog product carrying it, or a name suggestion from Open Food Facts.</summary>
    [Function("BarcodeLookup")]
    public Task<IActionResult> Barcode([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "barcode/{code}")] HttpRequest req, string code, FunctionContext ctx) =>
        Api.Run(async () => await barcodes.LookupAsync(code, ctx.CancellationToken));

    [Function("CatalogList")]
    public Task<IActionResult> List([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "catalog/{kind}")] HttpRequest req, string kind, FunctionContext ctx) =>
        Api.Run(async () => await catalog.ListAsync(kind, ctx.CancellationToken));

    [Function("CatalogGet")]
    public Task<IActionResult> Get([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "catalog/{kind}/{id}")] HttpRequest req, string kind, string id, FunctionContext ctx) =>
        Api.Run(async () => await catalog.GetRequiredAsync(kind, id, ctx.CancellationToken));

    [Function("CatalogCreate")]
    public Task<IActionResult> Create([HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "catalog/{kind}")] HttpRequest req, string kind, FunctionContext ctx) =>
        Api.Run(async () =>
        {
            var doc = catalog.Parse(kind, await Api.RawBody(req));
            doc.Id = "";
            doc.ETag = null;
            return await catalog.SaveAsync(doc, ctx.CancellationToken);
        });

    [Function("CatalogUpdate")]
    public Task<IActionResult> Update([HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "catalog/{kind}/{id}")] HttpRequest req, string kind, string id, FunctionContext ctx) =>
        Api.Run(async () =>
        {
            await catalog.GetRequiredAsync(kind, id, ctx.CancellationToken);
            var doc = catalog.Parse(kind, await Api.RawBody(req));
            doc.Id = id;
            return await catalog.SaveAsync(doc, ctx.CancellationToken);
        });

    [Function("CatalogDelete")]
    public Task<IActionResult> Delete([HttpTrigger(AuthorizationLevel.Anonymous, "delete", Route = "catalog/{kind}/{id}")] HttpRequest req, string kind, string id, FunctionContext ctx) =>
        Api.Run(async () =>
        {
            await catalog.DeleteAsync(kind, id, ctx.CancellationToken);
            // An archived product leaves every shopping list (the favourite lists are handled by DeleteAsync).
            if (kind == CatalogKinds.Product) await lists.RemoveProductsAsync([id], ctx.CancellationToken);
            return null;
        });

    [Function("ProductStock")]
    public Task<IActionResult> Stock([HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "catalog/product/{id}/stock")] HttpRequest req, string id, FunctionContext ctx) =>
        Api.Run(async () => await catalog.UpdateStockAsync(id, await Api.Body<StockRequest>(req), ctx.CancellationToken));

    /// <summary>Copies an Open Food Facts product photo (found by a barcode scan) into the images container.</summary>
    [Function("ImageImport")]
    public Task<IActionResult> ImportImage([HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "images/import")] HttpRequest req, FunctionContext ctx) =>
        Api.Run(async () => await images.ImportAsync(await Api.Body<ImportImageRequest>(req), ctx.CancellationToken));

    [Function("ImageUploadUrl")]
    public Task<IActionResult> UploadUrl([HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "images/upload-url")] HttpRequest req, FunctionContext ctx) =>
        Api.Run(async () => await images.CreateUploadUrlAsync(await Api.Body<UploadUrlRequest>(req), ctx.CancellationToken));
}

using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using ShoppingList.Api.Logic;
using ShoppingList.Api.Services;

namespace ShoppingList.Api.Functions;

internal static class Api
{
    public static async Task<IActionResult> Run(Func<Task<object?>> action)
    {
        try
        {
            var result = await action();
            return result is null ? new NoContentResult() : new OkObjectResult(result);
        }
        catch (ApiException e)
        {
            return new ObjectResult(new { error = e.Code, message = e.Message, details = e.Details }) { StatusCode = e.Status };
        }
    }

    public static async Task<T> Body<T>(HttpRequest req)
    {
        try
        {
            var body = await JsonSerializer.DeserializeAsync<T>(req.Body, CatalogService.Json);
            return body ?? throw new ApiException(400, "body_required", "Request body is required.");
        }
        catch (JsonException e)
        {
            throw new ApiException(400, "invalid_json", e.Message);
        }
    }

    public static async Task<string> RawBody(HttpRequest req)
    {
        using var reader = new StreamReader(req.Body);
        return await reader.ReadToEndAsync();
    }
}

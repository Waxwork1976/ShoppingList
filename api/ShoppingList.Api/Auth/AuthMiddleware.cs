using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Middleware;
using Microsoft.Extensions.Logging;
using ShoppingList.Api.Services;

namespace ShoppingList.Api.Auth;

/// <summary>Every HTTP function except health requires a valid bearer token from a household member.</summary>
public sealed class AuthMiddleware(ITokenValidator validator, AccessService access, ILogger<AuthMiddleware> log) : IFunctionsWorkerMiddleware
{
    public const string UserKey = "user";
    private static readonly HashSet<string> Anonymous = ["Health"];

    public async Task Invoke(FunctionContext context, FunctionExecutionDelegate next)
    {
        var http = context.GetHttpContext();
        if (http is null || Anonymous.Contains(context.FunctionDefinition.Name))
        {
            await next(context);
            return;
        }

        var header = http.Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            await Deny(http, 401, "unauthenticated");
            return;
        }

        var check = await validator.ValidateAsync(header["Bearer ".Length..].Trim(), context.CancellationToken);
        if (!check.IsValid || check.User is null)
        {
            log.LogInformation("Rejected token: {Reason}", check.Error);
            await Deny(http, 401, "invalid_token");
            return;
        }

        if (!await access.IsAllowedAsync(check.User, context.CancellationToken))
        {
            log.LogWarning("Account {Email} is not in the household", check.User.Email);
            await Deny(http, 403, "not_household");
            return;
        }

        context.Items[UserKey] = check.User;
        await next(context);
    }

    private static async Task Deny(HttpContext http, int status, string code)
    {
        http.Response.StatusCode = status;
        http.Response.ContentType = "application/json";
        if (status == 401) http.Response.Headers.WWWAuthenticate = "Bearer";
        await http.Response.WriteAsync(JsonSerializer.Serialize(new { error = code }));
    }
}

public static class FunctionContextUser
{
    public static UserInfo User(this FunctionContext context) =>
        context.Items.TryGetValue(AuthMiddleware.UserKey, out var u) && u is UserInfo user
            ? user
            : throw new InvalidOperationException("No authenticated user on this invocation.");
}

using Azure.AI.OpenAI;
using Azure.Identity;
using Azure.Storage.Blobs;
using Microsoft.Azure.Cosmos;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ShoppingList.Api;
using ShoppingList.Api.Auth;
using ShoppingList.Api.Data;
using ShoppingList.Api.Services;

var builder = FunctionsApplication.CreateBuilder(args);
builder.ConfigureFunctionsWebApplication();
builder.UseMiddleware<AuthMiddleware>();

var options = AppOptions.FromEnvironment(Environment.GetEnvironmentVariable);
var credential = new DefaultAzureCredential();

builder.Services.AddSingleton(options);
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddSingleton(_ =>
{
    var cosmosOptions = new CosmosClientOptions
    {
        UseSystemTextJsonSerializerWithOptions = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web),
        ApplicationName = "shoppinglist-api",
    };
    return string.IsNullOrEmpty(options.CosmosKey)
        ? new CosmosClient(options.CosmosEndpoint, credential, cosmosOptions)
        : new CosmosClient(options.CosmosEndpoint, options.CosmosKey, cosmosOptions);
});
builder.Services.AddSingleton<Db>();

builder.Services.AddSingleton(_ =>
    options.StorageBlobEndpoint.Contains("127.0.0.1") || options.StorageBlobEndpoint.Contains("localhost")
        ? new BlobServiceClient("UseDevelopmentStorage=true")
        : new BlobServiceClient(new Uri(options.StorageBlobEndpoint), credential));

builder.Services.AddSingleton<IPromoExtractor>(_ =>
    new OpenAiPromoExtractor(string.IsNullOrEmpty(options.OpenAiEndpoint)
        ? null
        : new AzureOpenAIClient(new Uri(options.OpenAiEndpoint), credential).GetChatClient(options.OpenAiDeployment)));

builder.Services.AddHttpClient(PromoService.HttpClientName, c =>
{
    c.Timeout = TimeSpan.FromSeconds(120); // weekly PDF flyers are tens of MB
    c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; PanierPromoReader/1.0)");
    c.DefaultRequestHeaders.AcceptLanguage.ParseAdd("fr-FR,fr;q=0.9,en;q=0.5");
}).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });

// Open Food Facts asks API clients to identify themselves with a User-Agent (no personal data here).
builder.Services.AddHttpClient(BarcodeService.HttpClientName, c =>
{
    c.Timeout = TimeSpan.FromSeconds(8);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("PanierShoppingList/1.0 (household shopping list)");
});

// Photo copies from Open Food Facts: no redirects, so only the checked image host is ever contacted.
builder.Services.AddHttpClient(ImageService.ImportHttpClientName, c =>
{
    c.Timeout = TimeSpan.FromSeconds(15);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("PanierShoppingList/1.0 (household shopping list)");
}).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });

builder.Services.AddSingleton<ITokenValidator, EntraTokenValidator>();
builder.Services.AddSingleton<SettingsService>();
builder.Services.AddSingleton<AccessService>();
builder.Services.AddSingleton<CatalogService>();
builder.Services.AddSingleton<ListService>();
builder.Services.AddSingleton<PromoService>();
builder.Services.AddSingleton<ImageService>();
builder.Services.AddSingleton<BarcodeService>();

builder.Build().Run();

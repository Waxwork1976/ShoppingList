using Azure.Storage.Blobs;
using Azure.Storage.Sas;
using ShoppingList.Api.Logic;
using ShoppingList.Api.Models;

namespace ShoppingList.Api.Services;

/// <summary>
/// Product photos in Blob Storage: short-lived, write-only SAS URLs for the browser to upload its own photos,
/// and server-side copies of Open Food Facts photos found by a barcode scan.
/// </summary>
public sealed class ImageService(BlobServiceClient blobs, AppOptions options, TimeProvider clock, IHttpClientFactory httpFactory)
{
    public const string ImportHttpClientName = "image-import";
    private const int MaxImportBytes = 2 * 1024 * 1024;

    /// <summary>Photo hosts of the Open Food Facts family (food, beauty, pet food, products).</summary>
    private static readonly HashSet<string> ImportHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "images.openfoodfacts.org", "static.openfoodfacts.org",
        "images.openbeautyfacts.org", "static.openbeautyfacts.org",
        "images.openpetfoodfacts.org", "static.openpetfoodfacts.org",
        "images.openproductsfacts.org", "static.openproductsfacts.org",
    };

    /// <summary>Only those photo hosts: the address comes from the browser, so nothing else may be fetched.</summary>
    public static bool IsImportable(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && u.IsDefaultPort && ImportHosts.Contains(u.Host);

    /// <summary>Copies an Open Food Facts product photo into the images container and returns its address.</summary>
    public async Task<ImportImageResponse> ImportAsync(ImportImageRequest req, CancellationToken ct = default)
    {
        Validation.Require(IsImportable(req.Url), "image_source_invalid", "Only Open Food Facts photos can be imported.");
        var http = httpFactory.CreateClient(ImportHttpClientName);
        using var res = await http.GetAsync(req.Url, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!res.IsSuccessStatusCode) throw new ApiException(502, "image_download_failed", "The photo could not be downloaded.");
        var type = res.Content.Headers.ContentType?.MediaType ?? "";
        Validation.Require(Extensions.TryGetValue(type, out var ext), "type_invalid", "The photo is not a JPEG, PNG, WebP, GIF or AVIF image.");
        Validation.Require(res.Content.Headers.ContentLength is null or <= MaxImportBytes, "image_too_large", "The photo is too large.");

        await using var source = await res.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await source.ReadAsync(chunk, ct)) > 0)
        {
            buffer.Write(chunk, 0, read);
            Validation.Require(buffer.Length <= MaxImportBytes, "image_too_large", "The photo is too large.");
        }
        buffer.Position = 0;

        var now = clock.GetUtcNow();
        var blob = blobs.GetBlobContainerClient(options.ImagesContainer).GetBlobClient($"products/{now:yyyyMM}/{Guid.NewGuid():n}{ext}");
        await blob.UploadAsync(buffer, new Azure.Storage.Blobs.Models.BlobUploadOptions
        {
            HttpHeaders = new Azure.Storage.Blobs.Models.BlobHttpHeaders { ContentType = type, CacheControl = "public, max-age=31536000, immutable" },
        }, ct);
        return new ImportImageResponse(blob.Uri.ToString());
    }

    private static readonly Dictionary<string, string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = ".jpg", ["image/png"] = ".png", ["image/webp"] = ".webp", ["image/gif"] = ".gif", ["image/avif"] = ".avif",
    };

    public async Task<UploadUrlResponse> CreateUploadUrlAsync(UploadUrlRequest req, CancellationToken ct = default)
    {
        Validation.Require(Extensions.TryGetValue(req.ContentType ?? "", out var ext), "type_invalid", "Use a JPEG, PNG, WebP, GIF or AVIF image.");
        var now = clock.GetUtcNow();
        var expires = now.AddMinutes(10);
        var container = blobs.GetBlobContainerClient(options.ImagesContainer);
        var blob = container.GetBlobClient($"products/{now:yyyyMM}/{Guid.NewGuid():n}{ext}");

        Uri sasUri;
        if (blob.CanGenerateSasUri)
        {
            // Local development with the storage emulator (shared key).
            sasUri = blob.GenerateSasUri(BlobSasPermissions.Create | BlobSasPermissions.Write, expires);
        }
        else
        {
            // Azure: user delegation SAS signed with the Function's managed identity, no account key involved.
            var key = await blobs.GetUserDelegationKeyAsync(now.AddMinutes(-5), expires, ct);
            var sas = new BlobSasBuilder
            {
                BlobContainerName = container.Name, BlobName = blob.Name, Resource = "b",
                StartsOn = now.AddMinutes(-5), ExpiresOn = expires, ContentType = req.ContentType,
            };
            sas.SetPermissions(BlobSasPermissions.Create | BlobSasPermissions.Write);
            sasUri = new BlobUriBuilder(blob.Uri) { Sas = sas.ToSasQueryParameters(key.Value, blobs.AccountName) }.ToUri();
        }
        return new UploadUrlResponse(sasUri.ToString(), blob.Uri.ToString(), expires);
    }
}

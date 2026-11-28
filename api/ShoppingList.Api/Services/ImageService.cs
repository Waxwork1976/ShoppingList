using Azure.Storage.Blobs;
using Azure.Storage.Sas;
using ShoppingList.Api.Logic;
using ShoppingList.Api.Models;

namespace ShoppingList.Api.Services;

/// <summary>Hands out short-lived, write-only SAS URLs so the browser uploads product photos straight to Blob Storage.</summary>
public sealed class ImageService(BlobServiceClient blobs, AppOptions options, TimeProvider clock)
{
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

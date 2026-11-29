using System.ClientModel;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Logging;
using ShoppingList.Api.Data;
using ShoppingList.Api.Logic;
using ShoppingList.Api.Models;

namespace ShoppingList.Api.Services;

/// <summary>Reads the store's promotions page with an AI model and ranks deals against the household's products.</summary>
public sealed class PromoService(
    Db db,
    CatalogService catalog,
    ListService lists,
    SettingsService settings,
    IPromoExtractor extractor,
    IHttpClientFactory httpFactory,
    TimeProvider clock,
    ILogger<PromoService> log)
{
    public const string HttpClientName = "promo-page";
    private const int MaxPageBytes = 4 * 1024 * 1024;
    /// <summary>Weekly flyers in PDF are large (the Coop one is about 32 MB).</summary>
    private const int MaxPdfBytes = 80 * 1024 * 1024;

    public async Task<PromoView> GetViewAsync(string? listId, CancellationToken ct = default)
    {
        var s = await settings.GetAsync(ct);
        var snapshot = await Db.ReadOrDefault<PromoSnapshot>(db.Promos, PromoSnapshot.DocId, PromoSnapshot.DocId, ct);
        if (snapshot is null) return new PromoView { Source = s.Promo };

        var products = (await catalog.GetSnapshotAsync(ct)).Products;
        var onList = new HashSet<string>();
        var id = listId ?? s.DefaultListId;
        if (id is not null)
        {
            try { onList = (await lists.GetViewAsync(id, ct)).Items.Select(i => i.ProductId).ToHashSet(); }
            catch (ApiException) { }
        }
        return new PromoView
        {
            Source = s.Promo, ReadAt = snapshot.ReadAt,
            Deals = PromoRanking.Rank(snapshot.Deals, products, onList),
        };
    }

    /// <summary>"Analyser le site": saves the address and reads it now.</summary>
    public async Task<PromoView> AnalyseAsync(AnalyseRequest req, CancellationToken ct = default)
    {
        Validation.Url(req.Url);
        await settings.UpdateAsync(s =>
        {
            s.Promo.StoreUrl = req.Url.Trim();
            s.Promo.StoreName = string.IsNullOrWhiteSpace(req.StoreName) ? new Uri(req.Url).Host : req.StoreName.Trim();
        }, ct);
        await RefreshAsync(ct);
        return await GetViewAsync(null, ct);
    }

    /// <summary>Used by the morning timer and "Actualiser".</summary>
    public async Task RefreshAsync(CancellationToken ct = default)
    {
        var s = await settings.GetAsync(ct, fresh: true);
        var url = s.Promo.StoreUrl;
        if (string.IsNullOrWhiteSpace(url)) return;

        try
        {
            var (text, readFrom) = await ReadSourceAsync(Validation.Url(url), ct);
            var products = (await catalog.GetSnapshotAsync(ct)).Products.Where(p => !p.Archived).Select(p => p.Name).ToList();
            var deals = await extractor.ExtractAsync(text, url, products, ct);

            await db.Promos.UpsertItemAsync(new PromoSnapshot
            {
                StoreUrl = readFrom, ReadAt = clock.GetUtcNow(), Deals = deals,
            }, new PartitionKey(PromoSnapshot.DocId), cancellationToken: ct);

            await settings.UpdateAsync(x =>
            {
                x.Promo.LastReadAt = clock.GetUtcNow();
                x.Promo.Status = deals.Count > 0 ? "ok" : "empty";
                x.Promo.Error = null;
            }, ct);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or ApiException or ClientResultException or JsonException or InvalidOperationException)
        {
            log.LogWarning(e, "Reading promotions from {Url} failed", url);
            await settings.UpdateAsync(x =>
            {
                x.Promo.Status = "error";
                x.Promo.Error = e switch
                {
                    ApiException a => a.Message,
                    HttpRequestException h when h.StatusCode is not null => $"The store answered {(int)h.StatusCode}.",
                    TaskCanceledException => "The store page took too long to answer.",
                    ClientResultException => "The AI model could not read the page.",
                    _ => "The page could not be read.",
                };
            }, ct);
            throw new ApiException(502, "promo_read_failed", "Could not read the promotions page.");
        }
    }

    /// <summary>
    /// The text to give the AI model, and the address it was read from:
    /// an ePaper flyer (this week's PDF, found from the saved address), any PDF, or a web page.
    /// </summary>
    private async Task<(string Text, string ReadFrom)> ReadSourceAsync(Uri uri, CancellationToken ct)
    {
        if (Epaper.TryParse(uri, out var given))
        {
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Zurich).DateTime);
            foreach (var catalog in Epaper.Candidates(given, today))
            {
                if (!await ExistsAsync(catalog.Description, ct)) continue;
                var (pdf, _, _) = await DownloadAsync(catalog.Pdf, MaxPdfBytes, ct);
                log.LogInformation("Reading the flyer {Catalog}", catalog.Name);
                return (ReadPdf(pdf), catalog.Pdf.ToString());
            }
            throw new ApiException(404, "flyer_not_found", "No flyer found for this week or the last one.");
        }

        var (body, mediaType, charset) = await DownloadAsync(uri, MaxPdfBytes, ct);
        if (mediaType == "application/pdf") return (ReadPdf(body), uri.ToString());
        if (body.Length > MaxPageBytes) throw new ApiException(400, "page_too_large", "The page is too large.");
        var encoding = System.Text.Encoding.UTF8;
        try { if (!string.IsNullOrWhiteSpace(charset)) encoding = System.Text.Encoding.GetEncoding(charset.Trim('"')); } catch (ArgumentException) { }
        return (HtmlText.Extract(encoding.GetString(body)), uri.ToString());
    }

    private static string ReadPdf(byte[] pdf)
    {
        try { return Epaper.PdfText(pdf); }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            throw new ApiException(502, "pdf_unreadable", "The flyer PDF could not be read.");
        }
    }

    private static readonly TimeZoneInfo Zurich = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    private async Task<bool> ExistsAsync(Uri uri, CancellationToken ct)
    {
        await EnsurePublicHostAsync(uri, ct);
        using var res = await httpFactory.CreateClient(HttpClientName).GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
        return res.IsSuccessStatusCode;
    }

    private async Task<(byte[] Body, string? MediaType, string? Charset)> DownloadAsync(Uri uri, int maxBytes, CancellationToken ct)
    {
        var http = httpFactory.CreateClient(HttpClientName);
        HttpResponseMessage res;
        // Redirects are followed by hand so every hop is checked against private networks.
        for (var hop = 0; ; hop++)
        {
            await EnsurePublicHostAsync(uri, ct);
            res = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
            if ((int)res.StatusCode is >= 300 and < 400 && res.Headers.Location is { } next && hop < 3)
            {
                uri = Validation.Url(new Uri(uri, next).ToString());
                res.Dispose();
                continue;
            }
            break;
        }
        using var _ = res;
        res.EnsureSuccessStatusCode();
        if (res.Content.Headers.ContentLength > maxBytes) throw new ApiException(400, "page_too_large", "The page is too large.");
        await using var stream = await res.Content.ReadAsStreamAsync(ct);
        using var limited = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buffer, ct)) > 0)
        {
            limited.Write(buffer, 0, read);
            if (limited.Length > maxBytes) throw new ApiException(400, "page_too_large", "The page is too large.");
        }
        return (limited.ToArray(), res.Content.Headers.ContentType?.MediaType, res.Content.Headers.ContentType?.CharSet);
    }

    /// <summary>Refuses addresses that resolve to private or local networks (the page address comes from users).</summary>
    private static async Task EnsurePublicHostAsync(Uri uri, CancellationToken ct)
    {
        var addresses = await Dns.GetHostAddressesAsync(uri.DnsSafeHost, ct);
        if (addresses.Length == 0 || addresses.Any(IsPrivate))
            throw new ApiException(400, "url_invalid", "The address must be a public website.");
    }

    public static bool IsPrivate(IPAddress ip)
    {
        if (IPAddress.IsLoopback(ip)) return true;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
            return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6UniqueLocal || ip.Equals(IPAddress.IPv6Any);
        var b = ip.GetAddressBytes();
        return b[0] switch
        {
            0 or 10 or 127 => true,
            169 => b[1] == 254,
            172 => b[1] is >= 16 and <= 31,
            192 => b[1] == 168,
            100 => b[1] is >= 64 and <= 127,
            _ => false,
        };
    }
}

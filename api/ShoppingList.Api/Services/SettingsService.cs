using Microsoft.Azure.Cosmos;
using ShoppingList.Api.Data;
using ShoppingList.Api.Logic;
using ShoppingList.Api.Models;

namespace ShoppingList.Api.Services;

public sealed class SettingsService(Db db, TimeProvider clock)
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(30);
    private AppSettings? _cached;
    private DateTimeOffset _cachedAt;

    public async Task<AppSettings> GetAsync(CancellationToken ct = default, bool fresh = false)
    {
        if (!fresh && _cached is not null && clock.GetUtcNow() - _cachedAt < CacheFor) return _cached;
        var s = await Db.ReadOrDefault<AppSettings>(db.Settings, AppSettings.DocId, AppSettings.DocId, ct) ?? new AppSettings();
        _cached = s;
        _cachedAt = clock.GetUtcNow();
        return s;
    }

    public async Task<AppSettings> SaveAsync(AppSettings settings, CancellationToken ct = default)
    {
        settings.Id = AppSettings.DocId;
        settings.Household = settings.Household
            .Where(m => !string.IsNullOrWhiteSpace(m.Email))
            .Select(m => { m.Email = m.Email.Trim().ToLowerInvariant(); m.Name = m.Name.Trim(); return m; })
            .DistinctBy(m => m.Email)
            .ToList();
        Validation.Settings(settings);
        var options = settings.ETag is null ? null : Db.IfMatch(settings.ETag);
        try
        {
            var r = await db.Settings.UpsertItemAsync(settings, new PartitionKey(AppSettings.DocId), options, ct);
            _cached = r.Resource;
            _cachedAt = clock.GetUtcNow();
            return r.Resource;
        }
        catch (CosmosException e) when (e.StatusCode == System.Net.HttpStatusCode.PreconditionFailed)
        {
            throw new ApiException(409, "conflict", "Settings were changed by someone else. Reload and try again.");
        }
    }

    /// <summary>Updates the settings document with a change function, retrying on concurrent writes.</summary>
    public async Task<AppSettings> UpdateAsync(Action<AppSettings> change, CancellationToken ct = default)
    {
        for (var attempt = 0; ; attempt++)
        {
            var s = await GetAsync(ct, fresh: true);
            change(s);
            try { return await SaveAsync(s, ct); }
            catch (ApiException e) when (e.Code == "conflict" && attempt < 3) { }
        }
    }
}

public sealed class AccessService(AppOptions options, SettingsService settings)
{
    public async Task<bool> IsAllowedAsync(Auth.UserInfo user, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(user.Email)) return false;
        if (options.AllowedUsers.Contains(user.Email, StringComparer.OrdinalIgnoreCase)) return true;
        var s = await settings.GetAsync(ct);
        return s.Household.Any(m => string.Equals(m.Email, user.Email, StringComparison.OrdinalIgnoreCase));
    }
}

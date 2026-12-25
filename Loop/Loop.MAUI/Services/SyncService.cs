using Loop.MAUI.Models;

namespace Loop.MAUI.Services;

public enum SyncStatus
{
    Success,
    SignInRequired,
    Failed
}

/// <summary>Items is always the full saved list, whatever the status.</summary>
public record SyncResult(SyncStatus Status, List<ShortsListDto> Items);

public class SyncService
{
    private readonly ApiService _api;
    private readonly ShortsDatabase _db;
    private readonly AuthService _authService;

    public SyncService(ApiService api, ShortsDatabase db, AuthService authService)
    {
        _api = api;
        _db = db;
        _authService = authService;
    }

    public async Task<SyncResult> SyncAsync(bool force = false)
    {
        try
        {
            string? token = await _authService.GetCurrentTokenAsync();

            if (string.IsNullOrEmpty(token))
            {
                // No valid token, return cached data only
                return new SyncResult(SyncStatus.SignInRequired, await _db.GetShortsAsync());
            }

            DateTime lastSync = Preferences.Get(Constants.LastSyncUtcName, Constants.MinDateTime);

            if (force) lastSync = Constants.MinDateTime;

            string url = $"https://loop.coderons.com/api/sync?lastSync={Uri.EscapeDataString(lastSync.ToString("O"))}";
            SyncViewModel<ShortsListDto> result = await _api.GetAsync<SyncViewModel<ShortsListDto>>(url, token);

            // Apply updates
            if (result.Updates?.Count > 0)
                await _db.SaveShortsAsync(result.Updates);

            // Apply deletes
            if (result.Deletes?.Count > 0)
                await _db.DeleteShortsAsync(result.Deletes);

            // Update sync timestamp
            Preferences.Set(Constants.LastSyncUtcName, result.ServerSyncTime);

            // Return the full merged list (not just the delta)
            return new SyncResult(SyncStatus.Success, await _db.GetShortsAsync());
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            // ApiService has already routed to the login page
            return new SyncResult(SyncStatus.SignInRequired, await _db.GetShortsAsync());
        }
        catch (Exception ex)
        {
            // Report the failure, with the saved list so playback can continue
            System.Diagnostics.Debug.WriteLine($"Sync error: {ex.Message}");
            return new SyncResult(SyncStatus.Failed, await _db.GetShortsAsync());
        }
    }

    public async Task<List<ShortsListDto>> LoadFromDbAsync()
    {
        return await _db.GetShortsAsync();
    }
}

using System.Text.Json;
using Loop.Core;

namespace Loop.MAUI.Services;

/// <summary>Preferences with JSON helpers. Keys come from Loop.Core.Keys so sign out can remove them by name.</summary>
public static class Prefs
{
    public static string? Get(string key)
    {
        string v = Preferences.Default.Get(key, "");
        return v.Length == 0 ? null : v;
    }

    public static void Set(string key, string? value)
    {
        if (string.IsNullOrEmpty(value)) Preferences.Default.Remove(key);
        else Preferences.Default.Set(key, value);
    }

    public static T? GetJson<T>(string key) where T : class
    {
        string? text = Get(key);
        if (text == null) return null;
        try { return JsonSerializer.Deserialize<T>(text); }
        catch (JsonException) { return null; }
    }

    public static void SetJson<T>(string key, T value) => Set(key, JsonSerializer.Serialize(value));
    public static void Remove(string key) => Preferences.Default.Remove(key);
}

/// <summary>The day follows the family's time zone from the server, not the phone's clock.</summary>
public static class FamilyClock
{
    public static DateOnly Today()
    {
        TimeZoneInfo tz = TimeZoneInfo.Local;
        string? id = Prefs.Get(Keys.FamilyTimeZone);
        if (id != null)
        {
            try { tz = TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (Exception) { tz = TimeZoneInfo.Local; }
        }
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, tz).DateTime);
    }
}

public interface ISecureStorageService
{
    Task<string?> GetAsync(string key);
    Task<bool> SetAsync(string key, string value);
    void Remove(string key);
}

/// <summary>
/// Secure storage only. If it fails the value is not saved anywhere else:
/// Get returns null and Set returns false, so the app asks for sign-in again. Never plain text.
/// </summary>
public class SecureStorageService : ISecureStorageService
{
    public async Task<string?> GetAsync(string key)
    {
        try { return await SecureStorage.Default.GetAsync(key).ConfigureAwait(false); }
        catch (Exception) { return null; }
    }

    public async Task<bool> SetAsync(string key, string value)
    {
        try { await SecureStorage.Default.SetAsync(key, value).ConfigureAwait(false); return true; }
        catch (Exception) { return false; }
    }

    public void Remove(string key)
    {
        try { SecureStorage.Default.Remove(key); }
        catch (Exception) { }
    }
}

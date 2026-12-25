using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Loop.Core;
using Loop.MAUI.Models;

namespace Loop.MAUI.Services;

public enum Outcome { Ok, SignInRequired, Offline, WrongPassword, TooManyTries, NotLoopServer, Failed }

public record ApiResult<T>(Outcome Outcome, T? Value = default)
{
    public bool Ok => Outcome == Outcome.Ok;
}

/// <summary>
/// Talks to the Loop server. HTTPS only. Refreshes the access token once on a 401.
/// A rejected sign-in never touches saved videos or lessons; it only clears the tokens.
/// </summary>
public class ServerClient(ISecureStorageService secure)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
#if DEBUG
    // Debug builds only: trust the local dev certificate, and only for the emulator's host-loopback address
    private readonly HttpClient _http = new(new HttpClientHandler
    {
        ServerCertificateCustomValidationCallback = (req, _, _, errors) => errors == System.Net.Security.SslPolicyErrors.None || req.RequestUri?.Host == "10.0.2.2"
    }) { Timeout = TimeSpan.FromSeconds(30) };
#else
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30) };
#endif
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    public string? Address => Prefs.Get(Keys.ServerAddress);

    // ---- no sign-in needed ----

    public async Task<ApiResult<HealthDto>> HealthAsync(string address)
    {
        try
        {
            using HttpResponseMessage r = await _http.GetAsync(address + "/api/health");
            if (!r.IsSuccessStatusCode) return new(Outcome.NotLoopServer);
            HealthDto? h = await r.Content.ReadFromJsonAsync<HealthDto>(Json);
            return h is { App: "Loop" } ? new(Outcome.Ok, h) : new(Outcome.NotLoopServer);
        }
        catch (HttpRequestException) { return new(Outcome.NotLoopServer); }
        catch (TaskCanceledException) { return new(Outcome.NotLoopServer); }
        catch (JsonException) { return new(Outcome.NotLoopServer); }
        catch (NotSupportedException) { return new(Outcome.NotLoopServer); }
    }

    public async Task<ApiResult<TokensDto>> LoginAsync(string email, string password)
    {
        string? address = Address;
        if (address == null) return new(Outcome.Failed);
        try
        {
            using HttpResponseMessage r = await _http.PostAsJsonAsync(address + "/api/v1/auth/login",
                new { email = email.Trim(), password, deviceName = DeviceInfo.Current.Name }, Json);
            if (r.StatusCode == HttpStatusCode.Unauthorized) return new(Outcome.WrongPassword);
            if (r.StatusCode == HttpStatusCode.TooManyRequests) return new(Outcome.TooManyTries);
            if (!r.IsSuccessStatusCode) return new(Outcome.Failed);
            TokensDto? t = await r.Content.ReadFromJsonAsync<TokensDto>(Json);
            if (t == null) return new(Outcome.Failed);
            if (!await SaveTokensAsync(t)) return new(Outcome.Failed);   // secure storage failed: don't pretend to be signed in
            Prefs.Set(Keys.FamilyTimeZone, t.TimeZone);
            return new(Outcome.Ok, t);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return new(Outcome.Offline); }
        catch (JsonException) { return new(Outcome.Failed); }
    }

    // ---- sign-in needed ----

    public async Task<bool> HasSessionAsync() => !string.IsNullOrEmpty(await secure.GetAsync(Keys.RefreshToken));

    public Task<ApiResult<ChildrenDto>> ChildrenAsync() => SendAsync<ChildrenDto>(HttpMethod.Get, "/api/v1/children");
    public Task<ApiResult<ChildDto>> CreateChildAsync(string nickname, string age) =>
        SendAsync<ChildDto>(HttpMethod.Post, "/api/v1/children", new { nickname, ageGroup = age });
    public Task<ApiResult<ChildDto>> UpdateChildAsync(int id, string nickname, string age) =>
        SendAsync<ChildDto>(HttpMethod.Put, $"/api/v1/children/{id}", new { nickname, ageGroup = age });
    public Task<ApiResult<ChildDto>> SetLimitsAsync(int id, int? loop, int learn) =>
        SendAsync<ChildDto>(HttpMethod.Put, $"/api/v1/children/{id}/limits", new { loopMinutes = loop, learnMinutes = learn, loopOff = loop == null });
    public Task<ApiResult<ChildDto>> UsageAsync(int childId, string date, int loopSeconds, int learnSeconds) =>
        SendAsync<ChildDto>(HttpMethod.Put, "/api/v1/usage", new { childId, date, loopSeconds, learnSeconds });
    public Task<ApiResult<object>> ProgressAsync(int childId, int lessonId, int lastStep, bool finished) =>
        SendAsync<object>(HttpMethod.Put, "/api/v1/progress", new { childId, lessonId, lastStep, finished });
    public Task<ApiResult<SyncDto>> SyncAsync(long after) => SendAsync<SyncDto>(HttpMethod.Get, $"/api/v1/sync?after={after}");

    public async Task<Outcome> VerifyPasswordAsync(string password)
    {
        ApiResult<object> r = await SendAsync<object>(HttpMethod.Post, "/api/v1/auth/verify-password", new { password }, wrongIs401: true);
        return r.Outcome;
    }

    public async Task LogoutAsync()
    {
        try { await SendAsync<object>(HttpMethod.Post, "/api/v1/auth/logout", null); }
        catch (Exception) { }
    }

    public async Task<HttpRequestMessage?> AuthorizedGetAsync(string url)
    {
        string? token = await ValidAccessTokenAsync();
        if (token == null) return null;
        HttpRequestMessage req = new(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return req;
    }

    public async Task<HttpResponseMessage> SendRawAsync(HttpRequestMessage req, CancellationToken ct) =>
        await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);

    private async Task<ApiResult<T>> SendAsync<T>(HttpMethod method, string path, object? body = null, bool wrongIs401 = false)
    {
        string? address = Address;
        if (address == null) return new(Outcome.Failed);
        for (int attempt = 0; attempt < 2; attempt++)
        {
            string? token = await ValidAccessTokenAsync();
            if (token == null) return new(Outcome.SignInRequired);
            try
            {
                using HttpRequestMessage req = new(method, address + path);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                if (body != null) req.Content = JsonContent.Create(body, options: Json);
                using HttpResponseMessage r = await _http.SendAsync(req);
                if (r.StatusCode == HttpStatusCode.Unauthorized)
                {
                    if (wrongIs401) return new(Outcome.WrongPassword);
                    // The token may just have expired: refresh once, then try again
                    if (attempt == 0 && await RefreshAsync(force: true)) continue;
                    return new(Outcome.SignInRequired);
                }
                if (r.StatusCode == HttpStatusCode.TooManyRequests) return new(Outcome.TooManyTries);
                if (!r.IsSuccessStatusCode) return new(Outcome.Failed);
                if (typeof(T) == typeof(object) || r.StatusCode == HttpStatusCode.NoContent) return new(Outcome.Ok);
                T? value = await r.Content.ReadFromJsonAsync<T>(Json);
                return value == null ? new(Outcome.Failed) : new(Outcome.Ok, value);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return new(Outcome.Offline); }
            catch (JsonException) { return new(Outcome.Failed); }
        }
        return new(Outcome.SignInRequired);
    }

    /// <summary>The access token if it is still good, a fresh one if it has expired, or null if the parent must sign in again.</summary>
    public async Task<string?> ValidAccessTokenAsync()
    {
        string? token = await secure.GetAsync(Keys.AccessToken);
        string? expires = await secure.GetAsync(Keys.AccessExpires);
        if (token != null && DateTime.TryParse(expires, null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime exp)
            && exp.ToUniversalTime() > DateTime.UtcNow.AddMinutes(1))
            return token;
        return await RefreshAsync(force: false) ? await secure.GetAsync(Keys.AccessToken) : null;
    }

    private async Task<bool> RefreshAsync(bool force)
    {
        await _refreshLock.WaitAsync();
        try
        {
            // Another caller may have refreshed while we waited
            if (!force)
            {
                string? current = await secure.GetAsync(Keys.AccessToken);
                string? exp = await secure.GetAsync(Keys.AccessExpires);
                if (current != null && DateTime.TryParse(exp, null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime e) && e.ToUniversalTime() > DateTime.UtcNow.AddMinutes(1))
                    return true;
            }
            string? refresh = await secure.GetAsync(Keys.RefreshToken);
            string? address = Address;
            if (refresh == null || address == null) return false;
            try
            {
                using HttpResponseMessage r = await _http.PostAsJsonAsync(address + "/api/v1/auth/refresh", new { refreshToken = refresh }, Json);
                if (r.StatusCode == HttpStatusCode.Unauthorized)
                {
                    // The server ended this session. Forget the tokens only; saved videos and lessons stay.
                    ClearTokens();
                    return false;
                }
                if (!r.IsSuccessStatusCode) return false;
                TokensDto? t = await r.Content.ReadFromJsonAsync<TokensDto>(Json);
                return t != null && await SaveTokensAsync(t);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { return false; }
        }
        finally { _refreshLock.Release(); }
    }

    private async Task<bool> SaveTokensAsync(TokensDto t)
    {
        bool ok = await secure.SetAsync(Keys.AccessToken, t.AccessToken)
            && await secure.SetAsync(Keys.AccessExpires, t.AccessExpires.ToUniversalTime().ToString("O"))
            && await secure.SetAsync(Keys.RefreshToken, t.RefreshToken)
            && await secure.SetAsync(Keys.DeviceId, t.DeviceId.ToString());
        if (!ok) ClearTokens();
        return ok;
    }

    public void ClearTokens()
    {
        secure.Remove(Keys.AccessToken);
        secure.Remove(Keys.AccessExpires);
        secure.Remove(Keys.RefreshToken);
    }
}

using Loop.MAUI.Handlers;
using Loop.MAUI.Pages;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Loop.MAUI.Services;

public class ApiService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IServiceProvider serviceProvider;
    private readonly HttpClient _http;

    public ApiService(IServiceProvider serviceProvider)
    {
        this.serviceProvider = serviceProvider;
        _http = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.All
        })
        {
            Timeout = TimeSpan.FromSeconds(30)
        };
    }

    private void HandleUnauthorized()
    {
        // Token rejected by the server: drop the token and route to login.
        // The email stays so that LoginAsync can tell whether a different account signs in.
        SecureStorage.Remove(Constants.TokenName);
        SecureStorage.Remove(Constants.TokenExpirationName);
        Preferences.Remove(Constants.TokenName);
        Preferences.Remove(Constants.TokenExpirationName);

        MainThread.BeginInvokeOnMainThread(() =>
        {
            NavigationHandler.NavigateTo(new LoginPage(serviceProvider));
        });
    }

    public async Task<T> PostAsync<T>(string url, object payload)
    {
        string json = JsonSerializer.Serialize(payload);
        using StringContent content = new(json, Encoding.UTF8, "application/json");

        using HttpResponseMessage response = await _http.PostAsync(url, content).ConfigureAwait(false);
        string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            // A 401 here means bad credentials, not an expired session: surface it to the login screen.
            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                throw new HttpRequestException(string.IsNullOrWhiteSpace(body) ? "Invalid email or password." : body.Trim('"'));

            throw new HttpRequestException($"{(int)response.StatusCode} {response.ReasonPhrase}: {body}");
        }

        return JsonSerializer.Deserialize<T>(body, JsonOptions)!;
    }

    public async Task<T> GetAsync<T>(string url, string token)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using HttpResponseMessage response = await _http.SendAsync(request).ConfigureAwait(false);
        string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                HandleUnauthorized();

            throw new HttpRequestException($"{(int)response.StatusCode} {response.ReasonPhrase}: {body}", null, response.StatusCode);
        }

        return JsonSerializer.Deserialize<T>(body, JsonOptions)!;
    }
}

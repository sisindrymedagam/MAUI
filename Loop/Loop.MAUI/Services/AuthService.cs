using Loop.MAUI.Models;
using System.Globalization;

namespace Loop.MAUI.Services;

public class AuthService
{
    private readonly ApiService _api;
    private readonly ShortsDatabase _db;
    private readonly ISecureStorageService _secureStorage;
    private readonly IValidationService _validationService;
    private readonly MediaCacheService _cache;

    public AuthService(ApiService api, ShortsDatabase db, ISecureStorageService secureStorage, IValidationService validationService, MediaCacheService cache)
    {
        _cache = cache;
        _api = api;
        _db = db;
        _secureStorage = secureStorage;
        _validationService = validationService;
    }

    /// <summary>
    /// True if someone has signed in on this phone, even if the token has since expired.
    /// Saved videos stay playable; a valid token is only needed to sync.
    /// </summary>
    public async Task<bool> HasSessionAsync()
    {
        try
        {
            return !string.IsNullOrWhiteSpace(await _secureStorage.GetAsync(Constants.TokenName).ConfigureAwait(false));
        }
        catch
        {
            return false;
        }
    }

    /// <summary>True if the saved token can still be used to sync. Never deletes anything.</summary>
    public async Task<bool> IsLoggedInAsync()
    {
        try
        {
            string? token = await _secureStorage.GetAsync(Constants.TokenName).ConfigureAwait(false);
            string? expirationStr = await _secureStorage.GetAsync(Constants.TokenExpirationName).ConfigureAwait(false);

            if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(expirationStr))
                return false;

            return TryParseUtc(expirationStr, out DateTime expirationUtc) && expirationUtc > DateTime.UtcNow;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Reads a round-trip ("O") date as UTC. A date with no time zone is taken to be UTC.</summary>
    private static bool TryParseUtc(string value, out DateTime utc)
    {
        utc = default;
        if (!DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime parsed))
            return false;

        utc = parsed.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(parsed, DateTimeKind.Utc)
            : parsed.ToUniversalTime();
        return true;
    }

    public async Task<AuthResponse> LoginAsync(string email, string password)
    {
        // Validate inputs
        var emailValidation = _validationService.ValidateEmail(email);
        if (!emailValidation.IsValid)
            throw new ArgumentException(emailValidation.ErrorMessage, nameof(email));

        var passwordValidation = _validationService.ValidatePassword(password);
        if (!passwordValidation.IsValid)
            throw new ArgumentException(passwordValidation.ErrorMessage, nameof(password));

        // Outside the try: a wrong password or no internet must not remove the existing session
        string url = "https://loop.coderons.com/account/token";
        var response = await _api.PostAsync<AuthResponse>(url, new { Email = email, Password = password }).ConfigureAwait(false);

        // Don't show one account's videos to another
        string? previousEmail = await GetCurrentUserEmailAsync().ConfigureAwait(false);
        if (!string.Equals(previousEmail, email, StringComparison.OrdinalIgnoreCase))
            await ClearLibraryAsync().ConfigureAwait(false);

        try
        {
            // Store credentials securely
            await _secureStorage.SetAsync(Constants.TokenName, response.Token).ConfigureAwait(false);
            await _secureStorage.SetAsync(Constants.TokenExpirationName, response.Expiration.ToString("O")).ConfigureAwait(false);
            await _secureStorage.SetAsync(Constants.UserEmailName, email).ConfigureAwait(false);

            return response;
        }
        catch
        {
            // Clear any partial data on error
            await _secureStorage.RemoveAsync(Constants.TokenName).ConfigureAwait(false);
            await _secureStorage.RemoveAsync(Constants.TokenExpirationName).ConfigureAwait(false);
            await _secureStorage.RemoveAsync(Constants.UserEmailName).ConfigureAwait(false);
            throw;
        }
    }

    private async Task ClearLibraryAsync()
    {
        await _db.DeleteAllShortsAsync().ConfigureAwait(false);
        _cache.ClearCache();
        Preferences.Remove(Constants.CurrentVideoIndexName);
        Preferences.Remove(Constants.CurrentVideoIdName);
    }

    public async Task LogoutAsync()
    {
        try
        {
            SecureStorage.RemoveAll();
            // Clear database
            await _db.DeleteAllShortsAsync().ConfigureAwait(false);
            _cache.ClearCache();
            Preferences.Clear();
        }
        catch (Exception ex)
        {
            // Log error but don't throw - we want logout to succeed even if cleanup fails
            System.Diagnostics.Debug.WriteLine($"Logout cleanup error: {ex.Message}");
        }
    }

    public async Task<string?> GetCurrentTokenAsync()
    {
        try
        {
            if (await IsLoggedInAsync().ConfigureAwait(false))
            {
                return await _secureStorage.GetAsync(Constants.TokenName).ConfigureAwait(false);
            }
            return null;
        }
        catch
        {
            return null;
        }
    }

    public async Task<string?> GetCurrentUserEmailAsync()
    {
        try
        {
            return await _secureStorage.GetAsync(Constants.UserEmailName).ConfigureAwait(false);
        }
        catch
        {
            return null;
        }
    }
}

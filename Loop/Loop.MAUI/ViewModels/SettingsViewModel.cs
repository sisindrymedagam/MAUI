using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Loop.MAUI.Handlers;
using Loop.MAUI.Models;
using Loop.MAUI.Pages;
using Loop.MAUI.Services;
using System.Collections.ObjectModel;

namespace Loop.MAUI.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly SyncService _syncService;
    private readonly AuthService _authService;
    private readonly MediaCacheService _cacheService;
    private readonly ShortsDatabase _db;
    private readonly ISecureStorageService secureStorageService;
    private readonly IServiceProvider serviceProvider;

    [ObservableProperty] private string? userEmail;

    public ObservableCollection<SyncDetail> SyncDetails { get; set; }

    public SettingsViewModel(SyncService syncService,
        AuthService authService,
        ShortsDatabase db,
        MediaCacheService cacheService,
        ISecureStorageService secureStorageService,
        IServiceProvider serviceProvider)
    {
        _syncService = syncService;
        _authService = authService;
        _db = db;
        _cacheService = cacheService;
        this.serviceProvider = serviceProvider;
        this.secureStorageService = secureStorageService;
        // Load from local DB
        _ = LoadInfo();
    }

    private async Task LoadInfo()
    {
        UserEmail = await secureStorageService.GetAsync(Constants.UserEmailName);

        SyncDetails =
    [
        new SyncDetail { Label = "Last sync: ", Value = Preferences.Get(Constants.LastSyncUtcName, Constants.MinDateTime).ToString("dd MMM yyyy HH:mm") },
        new SyncDetail { Label = "Videos count: ", Value = (await _db.GetShortsCountAsync()).ToString() },
        new SyncDetail { Label = "Database: ", Value = Constants.DatabasePath },
        new SyncDetail { Label = "Cache path: ", Value = FileSystem.CacheDirectory },
        new SyncDetail { Label = "Videos cached: ", Value = _cacheService.GetCachedFilesCount().ToString() }
    ];
        OnPropertyChanged(nameof(SyncDetails));
    }

    [RelayCommand]
    private async Task ForceSyncAsync()
    {
        bool isloggedin = await _authService.IsLoggedInAsync();
        if (!isloggedin)
        {
            NavigationHandler.NavigateTo(new LoginPage(serviceProvider));
            return;
        }

        SyncResult result = await _syncService.SyncAsync(true);

        // ApiService has already opened the login page
        if (result.Status == SyncStatus.SignInRequired) return;

        Page? page = Application.Current?.Windows.FirstOrDefault()?.Page;

        if (result.Status == SyncStatus.Failed)
        {
            if (page != null)
                await page.DisplayAlertAsync("Sync", "Couldn't check for new videos. Your saved ones still work.", "OK");
            return;
        }

        // Remove videos deleted on the server, then replace saved copies one at a time.
        // Videos not saved yet are downloaded by the player page.
        _cacheService.EnforceCacheLimit([.. result.Items.Select(s => s.Id)]);
        bool allRefreshed = await RefreshSavedVideosAsync(result.Items);

        Preferences.Set(Constants.CurrentVideoIndexName, 0);
        Preferences.Remove(Constants.CurrentVideoIdName);
        await LoadInfo();

        if (page != null)
            await page.DisplayAlertAsync("Sync",
                allRefreshed ? "Your videos are up to date." : "The list is up to date, but some videos couldn't be updated. Your saved copies still work.",
                "OK");
        NavigationHandler.NavigateTo(new MainPage(serviceProvider));
    }

    private async Task<bool> RefreshSavedVideosAsync(List<ShortsListDto> items)
    {
        bool allRefreshed = true;
        int failuresInARow = 0;

        foreach (ShortsListDto item in items)
        {
            try
            {
                if (_cacheService.GetCachedPath(item.Id, item.URL) is null) continue;
                await _cacheService.RefreshAsync(item.Id, item.URL);
                failuresInARow = 0;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Refresh failed: {ex.Message}");
                allRefreshed = false;
                if (++failuresInARow >= 3) break; // connection is probably gone
            }
        }

        return allRefreshed;
    }

    [RelayCommand]
    private async Task LogoutAsync()
    {
        Page? page = Application.Current?.Windows.FirstOrDefault()?.Page;
        if (page == null) return;
        bool confirm = await page.DisplayAlertAsync(
        "Logout",
        "This will clear all cached videos and log you out. Continue?",
        "Yes", "No");

        if (!confirm) return;

        await _authService.LogoutAsync();
        NavigationHandler.NavigateTo(new LoginPage(serviceProvider));
    }

}

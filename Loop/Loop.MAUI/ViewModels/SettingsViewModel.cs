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

        await _syncService.SyncAsync(true);
        _cacheService.ClearCache();
        Preferences.Set(Constants.CurrentVideoIndexName, 0);
        Preferences.Remove(Constants.CurrentVideoIdName);
        await LoadInfo();

        Page? page = Application.Current?.Windows.FirstOrDefault()?.Page;
        if (page != null)
            await page.DisplayAlertAsync("Sync", "Sync completed. Go back to reload your videos.", "OK");
        NavigationHandler.NavigateTo(new MainPage(serviceProvider));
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

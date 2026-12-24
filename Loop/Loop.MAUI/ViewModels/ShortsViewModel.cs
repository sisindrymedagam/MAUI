using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Loop.MAUI.Models;
using Loop.MAUI.Services;
using System.Collections.ObjectModel;
using System.Diagnostics;

namespace Loop.MAUI.ViewModels;

public partial class ShortsViewModel : ObservableObject
{
    private readonly SyncService _syncService;
    private readonly MediaCacheService _cacheService;

    private int _index = 0;

    [ObservableProperty]
    private string playPosition = string.Empty; // <-- NEW

    [ObservableProperty]
    private ShortsListDto? currentVideo;

    public ObservableCollection<ShortsListDto> Shorts { get; } = [];

    public ShortsViewModel(SyncService syncService, MediaCacheService cacheService)
    {
        _syncService = syncService;
        _cacheService = cacheService;
    }

    public async Task LoadOrSyncAsync()
    {
        try
        {
            List<ShortsListDto> items = await _syncService.LoadFromDbAsync();

            await LoadListAsync(items);

            // 2. Background sync with API
            _ = Task.Run(async () =>
            {
                // SyncAsync returns the full merged list from the local DB
                List<ShortsListDto> merged = await _syncService.SyncAsync();

                if (merged.Count != Shorts.Count || merged.Select(m => m.Id).Except(Shorts.Select(x => x.Id)).Any())
                {
                    await MainThread.InvokeOnMainThreadAsync(() => LoadListAsync(merged));
                }
                _cacheService.EnforceCacheLimit([.. merged.Select(m => m.Id)]);
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
    }

    private async Task LoadListAsync(List<ShortsListDto> items)
    {
        int? currentId = CurrentVideo?.Id;
        Shorts.Clear();
        foreach (ShortsListDto s in items)
            Shorts.Add(s);

        if (Shorts.Count > 0)
        {
            LoadCurrentVideoPosition(currentId);

            var nextVideo = _index + 1 < Shorts.Count ? Shorts[_index + 1] : null;

            // Pre-cache next
            CacheVideo(nextVideo);

            if (CurrentVideo?.Id != Shorts[_index].Id)
                await UpdatePlayPositionAsync(Shorts[_index]);
            else
                PlayPosition = $"{_index + 1} / {Shorts.Count}";
        }
        else
        {
            CurrentVideo = null;
            PlayPosition = string.Empty;
        }
    }

    private void CacheVideo(ShortsListDto? shortVid)
    {
        // Pre-cache next
        if (shortVid != null)
        {
            _ = Task.Run(() => _cacheService.GetOrDownloadAsync(shortVid.Id, shortVid.URL));
        }
    }

    [RelayCommand]
    private async Task Next()
    {
        if (Shorts.Count == 0) return;

        if (_index < Shorts.Count - 1)
            _index++;
        else
            _index = 0;

        await UpdatePlayPositionAsync(Shorts[_index]);

        var nextVideo = _index + 1 < Shorts.Count ? Shorts[_index + 1] : null;
        // Pre-cache next
        CacheVideo(nextVideo);

    }

    [RelayCommand]
    private async Task Previous()
    {
        if (Shorts.Count == 0) return;

        if (_index > 0)
            _index--;
        else
            _index = Shorts.Count - 1;

        await UpdatePlayPositionAsync(Shorts[_index]);
    }

    private async Task UpdatePlayPositionAsync(ShortsListDto shortVid)
    {
        try
        {
            shortVid.LocalPath = await _cacheService.GetOrDownloadAsync(shortVid.Id, shortVid.URL);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Download failed: {ex.Message}");
            shortVid.LocalPath = shortVid.URL; // fall back to streaming
        }
        CurrentVideo = shortVid;
        PlayPosition = $"{_index + 1} / {Shorts.Count}";
        SaveCurrentVideoPosition();
    }

    private void SaveCurrentVideoPosition()
    {
        Preferences.Set(Constants.CurrentVideoIndexName, _index);
        if (_index >= 0 && _index < Shorts.Count)
            Preferences.Set(Constants.CurrentVideoIdName, Shorts[_index].Id);
    }

    private void LoadCurrentVideoPosition(int? preferId)
    {
        int id = preferId ?? Preferences.Get(Constants.CurrentVideoIdName, -1);
        int found = id < 0 ? -1 : Shorts.ToList().FindIndex(x => x.Id == id);
        _index = found >= 0 ? found : 0;
    }
}

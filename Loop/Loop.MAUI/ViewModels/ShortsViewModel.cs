using CommunityToolkit.Mvvm.ComponentModel;
using Loop.MAUI.Models;
using Loop.MAUI.Services;
using System.Collections.ObjectModel;
using System.Diagnostics;

namespace Loop.MAUI.ViewModels;

public partial class ShortsViewModel : ObservableObject
{
    // How long a child waits for one video before the app gives up and says so.
    // The download itself carries on in the background.
    private static readonly TimeSpan PrepareTimeout = TimeSpan.FromSeconds(10);

    private readonly SyncService _syncService;
    private readonly MediaCacheService _cacheService;

    private int _index = 0;
    private bool _isLoading = false;
    private CancellationTokenSource? _downloads;

    [ObservableProperty]
    private string playPosition = string.Empty; // <-- NEW

    [ObservableProperty]
    private ShortsListDto? currentVideo;

    /// <summary>Message shown over the player. Empty when there is nothing to say.</summary>
    [ObservableProperty]
    private string statusMessage = string.Empty;

    public ObservableCollection<ShortsListDto> Shorts { get; } = [];

    public ShortsViewModel(SyncService syncService, MediaCacheService cacheService)
    {
        _syncService = syncService;
        _cacheService = cacheService;
    }

    /// <summary>Shows saved videos, syncs, then downloads the rest. Call on the UI thread.</summary>
    public async Task LoadOrSyncAsync()
    {
        if (_isLoading) return;
        _isLoading = true;

        try
        {
            if (CurrentVideo is null)
                StatusMessage = "Getting videos ready...";

            // 1. Saved videos first, so the app works offline
            List<ShortsListDto> items = await _syncService.LoadFromDbAsync();
            if (items.Count > 0)
                await LoadListAsync(items);

            // 2. Sync with the API
            SyncResult result = await Task.Run(() => _syncService.SyncAsync());

            bool changed = result.Items.Count != Shorts.Count
                || result.Items.Select(m => m.Id).Except(Shorts.Select(x => x.Id)).Any();
            if (changed || CurrentVideo is null)
                await LoadListAsync(result.Items);

            if (result.Status == SyncStatus.Success)
                _cacheService.EnforceCacheLimit([.. result.Items.Select(m => m.Id)]);

            ShowSyncStatus(result.Status);

            // 3. Save the whole list for offline use
            StartDownloads();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            if (CurrentVideo is null)
                StatusMessage = "Can't get videos. Check the Wi-Fi, then tap to try again.";
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void ShowSyncStatus(SyncStatus status)
    {
        if (status == SyncStatus.SignInRequired)
            StatusMessage = "Ask a parent to sign in again to get new videos.";
        else if (CurrentVideo is not null)
            StatusMessage = string.Empty;
        else if (status == SyncStatus.Success && Shorts.Count == 0)
            StatusMessage = "No videos yet. Ask a parent to add some.";
        else if (status == SyncStatus.Success)
            StatusMessage = "Still downloading. The first video will start when it's ready.";
        else
            StatusMessage = "Can't get videos. Check the Wi-Fi, then tap to try again.";
    }

    private async Task LoadListAsync(List<ShortsListDto> items)
    {
        int? currentId = CurrentVideo?.Id;
        Shorts.Clear();
        foreach (ShortsListDto s in items)
            Shorts.Add(s);

        if (Shorts.Count == 0)
        {
            CurrentVideo = null;
            PlayPosition = string.Empty;
            return;
        }

        LoadCurrentVideoPosition(currentId);

        if (CurrentVideo?.Id == Shorts[_index].Id)
        {
            PlayPosition = $"{_index + 1} / {Shorts.Count}";
            return;
        }

        ShortsListDto? ready = await FindReadyAsync(_index, 1);
        if (ready is not null)
            Show(ready);
    }

    /// <summary>
    /// Finds the video to move to and makes sure it is on the phone, while the current one keeps playing.
    /// Returns null, with a message on screen, if there is nothing ready to move to.
    /// </summary>
    public async Task<ShortsListDto?> PrepareMoveAsync(bool next)
    {
        if (CurrentVideo is null || Shorts.Count < 2) return null;

        int currentId = CurrentVideo.Id;
        int step = next ? 1 : -1;
        ShortsListDto wanted = Shorts[Wrap(_index + step, Shorts.Count)];

        if (_cacheService.GetCachedPath(wanted.Id, wanted.URL) is null)
            StatusMessage = "Getting the next video ready...";

        ShortsListDto? ready = await FindReadyAsync(_index + step, step);
        if (ready is null || ready.Id == currentId)
        {
            StatusMessage = "That video isn't ready yet. Check the Wi-Fi and try again.";
            return null;
        }

        return ready;
    }

    /// <summary>Puts a prepared video on screen.</summary>
    public void Show(ShortsListDto video)
    {
        // The list may have changed while the video was being prepared
        int found = Shorts.ToList().FindIndex(x => x.Id == video.Id);
        if (found < 0) return;

        _index = found;
        CurrentVideo = video;
        PlayPosition = $"{_index + 1} / {Shorts.Count}";
        StatusMessage = string.Empty;
        SaveCurrentVideoPosition();

        // Needed when the list is bigger than the cache and wasn't downloaded in full
        ShortsListDto? following = _index + 1 < Shorts.Count ? Shorts[_index + 1] : null;
        if (following is not null)
            _ = Task.Run(() => TryPrepareAsync(following));
    }

    /// <summary>The video at start if it can be made ready in time, otherwise the nearest saved one in that direction.</summary>
    private async Task<ShortsListDto?> FindReadyAsync(int start, int step)
    {
        List<ShortsListDto> list = [.. Shorts];

        ShortsListDto wanted = list[Wrap(start, list.Count)];
        if (await TryPrepareAsync(wanted))
            return wanted;

        for (int i = 1; i < list.Count; i++)
        {
            ShortsListDto candidate = list[Wrap(start + i * step, list.Count)];
            string? path = _cacheService.GetCachedPath(candidate.Id, candidate.URL);
            if (path is not null)
            {
                candidate.LocalPath = path;
                return candidate;
            }
        }

        return null;
    }

    private async Task<bool> TryPrepareAsync(ShortsListDto video)
    {
        try
        {
            video.LocalPath = await _cacheService.GetOrDownloadAsync(video.Id, video.URL).WaitAsync(PrepareTimeout);
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Video {video.Id} not ready: {ex.Message}");
            return false;
        }
    }

    private void StartDownloads()
    {
        _downloads?.Cancel();
        if (Shorts.Count == 0) return;

        _downloads = new CancellationTokenSource();
        CancellationToken token = _downloads.Token;

        // Nearest first: from the current video to the end, then the ones before it
        List<ShortsListDto> order = [.. Shorts.Skip(_index), .. Shorts.Take(_index)];
        _ = Task.Run(() => DownloadAllAsync(order, token));
    }

    private async Task DownloadAllAsync(List<ShortsListDto> videos, CancellationToken token)
    {
        int failuresInARow = 0;

        foreach (ShortsListDto video in videos)
        {
            if (token.IsCancellationRequested) return;

            try
            {
                if (_cacheService.GetCachedPath(video.Id, video.URL) is not null) continue;

                // Stop at the cache limit instead of downloading files that would be evicted again
                if (_cacheService.GetCacheSizeBytes() + (video.Size ?? 0) > MediaCacheService.MaxCacheBytes) break;

                string path = await _cacheService.GetOrDownloadAsync(video.Id, video.URL);
                failuresInARow = 0;

                // First video took longer than PrepareTimeout: show it now that it has arrived
                if (CurrentVideo is null && !token.IsCancellationRequested)
                {
                    await MainThread.InvokeOnMainThreadAsync(() =>
                    {
                        if (CurrentVideo is not null) return;
                        video.LocalPath = path;
                        Show(video);
                    });
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Download failed: {ex.Message}");
                if (++failuresInARow >= 3) break; // offline; try again at the next load
            }
        }

        if (CurrentVideo is null && !token.IsCancellationRequested)
        {
            await MainThread.InvokeOnMainThreadAsync(() =>
                StatusMessage = "Can't get videos. Check the Wi-Fi, then tap to try again.");
        }
    }

    private static int Wrap(int index, int count) => ((index % count) + count) % count;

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

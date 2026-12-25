using System.Collections.Concurrent;

namespace Loop.MAUI.Services;

public class MediaCacheService
{
    public const long MaxCacheBytes = 500L * 1024 * 1024;

    // A download may take as long as it needs, but not go this long without receiving data
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(30);

    private readonly HttpClient _httpClient = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly ConcurrentDictionary<int, Lazy<Task<string>>> _inflight = new();
    private readonly ISecureStorageService _secureStorage;

    public MediaCacheService(ISecureStorageService secureStorage)
    {
        _secureStorage = secureStorage;
    }

    private static string CacheDir
    {
        get
        {
            string dir = Path.Combine(FileSystem.CacheDirectory, "videos");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    private static string GetCachePath(int id, string url)
    {
        string ext = Path.GetExtension(new Uri(url, UriKind.RelativeOrAbsolute).IsAbsoluteUri ? new Uri(url).AbsolutePath : url);
        if (string.IsNullOrWhiteSpace(ext))
            ext = ".mp4";

        return Path.Combine(CacheDir, $"{id}{ext}");
    }

    /// <summary>Returns the saved file's path, or null if this video isn't on the phone.</summary>
    public string? GetCachedPath(int id, string url)
    {
        string localPath = GetCachePath(id, url);
        return File.Exists(localPath) ? localPath : null;
    }

    public long GetCacheSizeBytes()
    {
        return new DirectoryInfo(CacheDir).GetFiles().Sum(f => f.Length);
    }

    /// <summary>
    /// Downloads the video again and replaces the saved copy only once the new one is complete.
    /// If the download fails, the old copy is untouched.
    /// </summary>
    public Task<string> RefreshAsync(int id, string url)
    {
        string localPath = GetCachePath(id, url);
        return _inflight.GetOrAdd(id, _ => new Lazy<Task<string>>(() => DownloadAsync(id, url, localPath, overwrite: true))).Value;
    }

    /// <summary>
    /// Returns cached file if available, otherwise downloads and caches it.
    /// Concurrent requests for the same video share a single download.
    /// </summary>
    public Task<string> GetOrDownloadAsync(int id, string url)
    {
        string localPath = GetCachePath(id, url);
        if (File.Exists(localPath))
            return Task.FromResult(localPath);

        Lazy<Task<string>> lazy = _inflight.GetOrAdd(id, _ => new Lazy<Task<string>>(() => DownloadAsync(id, url, localPath)));
        return lazy.Value;
    }

    private async Task<string> DownloadAsync(int id, string url, string localPath, bool overwrite = false)
    {
        string tempPath = localPath + ".tmp";
        try
        {
            if (!overwrite && File.Exists(localPath))
                return localPath;

            using CancellationTokenSource stall = new(StallTimeout);
            // The server only serves videos to signed-in phones
            using HttpRequestMessage request = new(HttpMethod.Get, url);
            string? token = await _secureStorage.GetAsync(Constants.TokenName).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(token))
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

            using (HttpResponseMessage response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stall.Token).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                await using Stream stream = await response.Content.ReadAsStreamAsync(stall.Token).ConfigureAwait(false);
                await using FileStream fileStream = File.Create(tempPath);

                byte[] buffer = new byte[81920];
                int read;
                while ((read = await stream.ReadAsync(buffer, stall.Token).ConfigureAwait(false)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, read)).ConfigureAwait(false);
                    stall.CancelAfter(StallTimeout); // data arrived, restart the clock
                }
            }

            // Atomic publish: a file at the final path is always complete
            File.Move(tempPath, localPath, overwrite: true);
            return localPath;
        }
        catch
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            throw;
        }
        finally
        {
            _inflight.TryRemove(id, out _);
        }
    }

    /// <summary>Clears all cached videos.</summary>
    public void ClearCache()
    {
        foreach (string f in Directory.GetFiles(CacheDir))
        {
            try { File.Delete(f); } catch { }
        }
    }

    public int GetCachedFilesCount()
    {
        return Directory.GetFiles(CacheDir).Count(f => !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Removes cached files for videos that no longer exist and trims to a size limit (oldest access first).</summary>
    public void EnforceCacheLimit(IReadOnlyCollection<int> keepIds, long maxSizeBytes = MaxCacheBytes)
    {
        List<FileInfo> files = [.. new DirectoryInfo(CacheDir).GetFiles().Where(f => !f.Name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))];

        foreach (FileInfo f in files.ToList())
        {
            if (int.TryParse(Path.GetFileNameWithoutExtension(f.Name), out int id) && !keepIds.Contains(id))
            {
                try { f.Delete(); files.Remove(f); } catch { }
            }
        }

        long total = files.Sum(f => f.Length);
        foreach (FileInfo f in files.OrderBy(f => f.LastAccessTimeUtc))
        {
            if (total <= maxSizeBytes) break;
            try { total -= f.Length; f.Delete(); } catch { }
        }
    }
}

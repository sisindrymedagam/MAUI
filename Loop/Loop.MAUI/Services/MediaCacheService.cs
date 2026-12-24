using System.Collections.Concurrent;

namespace Loop.MAUI.Services;

public class MediaCacheService
{
    private readonly HttpClient _httpClient = new();
    private readonly ConcurrentDictionary<int, Lazy<Task<string>>> _inflight = new();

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

    private async Task<string> DownloadAsync(int id, string url, string localPath)
    {
        string tempPath = localPath + ".tmp";
        try
        {
            if (File.Exists(localPath))
                return localPath;

            using (HttpResponseMessage response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                await using Stream stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                await using FileStream fileStream = File.Create(tempPath);
                await stream.CopyToAsync(fileStream).ConfigureAwait(false);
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
    public void EnforceCacheLimit(IReadOnlyCollection<int> keepIds, long maxSizeBytes = 500L * 1024 * 1024)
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

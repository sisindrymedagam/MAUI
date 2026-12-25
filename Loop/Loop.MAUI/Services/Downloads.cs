using System.Collections.Concurrent;

namespace Loop.MAUI.Services;

/// <summary>
/// Saves every video on the phone, named with its version so a replaced file downloads again.
/// A file at its final path is always complete. Failed downloads delete nothing.
/// </summary>
public class Downloads(ServerClient server)
{
    public const long LoopCapBytes = 500L * 1024 * 1024;
    private static readonly TimeSpan Stall = TimeSpan.FromSeconds(30);
    private readonly ConcurrentDictionary<string, Lazy<Task<bool>>> _inflight = new();

    public static string Dir
    {
        get
        {
            string dir = Path.Combine(FileSystem.AppDataDirectory, "media");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static string PathFor(int id, int version) => Path.Combine(Dir, $"{id}_v{version}.mp4");
    public static bool IsSaved(int id, int version) => File.Exists(PathFor(id, version));

    /// <summary>Downloads one video unless it is already saved. Returns true if it is saved afterwards.</summary>
    public Task<bool> EnsureAsync(int id, int version, string url)
    {
        if (IsSaved(id, version)) return Task.FromResult(true);
        string key = $"{id}_v{version}";
        return _inflight.GetOrAdd(key, _ => new Lazy<Task<bool>>(() => DownloadAsync(key, id, version, url))).Value;
    }

    private async Task<bool> DownloadAsync(string key, int id, int version, string url)
    {
        string final = PathFor(id, version), temp = final + ".tmp";
        try
        {
            using CancellationTokenSource stall = new(Stall);
            using HttpRequestMessage? req = await server.AuthorizedGetAsync(url);
            if (req == null) return false;
            using HttpResponseMessage r = await server.SendRawAsync(req, stall.Token);
            if (!r.IsSuccessStatusCode) return false;
            await using (Stream s = await r.Content.ReadAsStreamAsync(stall.Token))
            await using (FileStream f = File.Create(temp))
            {
                byte[] buffer = new byte[81920];
                int n;
                while ((n = await s.ReadAsync(buffer, stall.Token)) > 0)
                {
                    await f.WriteAsync(buffer.AsMemory(0, n), stall.Token);
                    stall.CancelAfter(Stall);   // data arrived, restart the clock
                }
            }
            File.Move(temp, final, overwrite: true);
            return true;
        }
        catch (Exception) { return false; }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { }
            _inflight.TryRemove(key, out _);
        }
    }

    /// <summary>Removes files no longer wanted. Called only after a sync that finished without errors.</summary>
    public static void Prune(IEnumerable<(int Id, int Version)> keep)
    {
        HashSet<string> names = keep.Select(k => Path.GetFileName(PathFor(k.Id, k.Version))).ToHashSet();
        foreach (string f in Directory.GetFiles(Dir))
        {
            if (!names.Contains(Path.GetFileName(f)))
            {
                try { File.Delete(f); } catch (IOException) { }
            }
        }
    }

    public static void EraseAll()
    {
        try { Directory.Delete(Dir, recursive: true); } catch (Exception) { }
    }

    public static (int Count, long Bytes) Usage()
    {
        string[] files = Directory.GetFiles(Dir, "*.mp4");
        return (files.Length, files.Sum(f => new FileInfo(f).Length));
    }
}

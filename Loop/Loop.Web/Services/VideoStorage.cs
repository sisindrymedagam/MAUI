namespace Loop.Web.Services;

/// <summary>
/// Private video folder, outside wwwroot. Files are only reachable through MediaController.
/// In Docker this is a mounted volume (Storage:Path, default /data/videos).
/// </summary>
public class VideoStorage
{
    public string Root { get; }

    /// <summary>Uploads in progress and files waiting for conversion.</summary>
    public string Incoming => Path.Combine(Root, "incoming");

    public VideoStorage(IConfiguration configuration, IWebHostEnvironment env)
    {
        string configured = configuration["Storage:Path"] ?? Path.Combine(env.ContentRootPath, "App_Data", "videos");
        Root = Path.GetFullPath(configured);
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(Incoming);
    }

    /// <summary>Returns the full path for a key, or null if the key tries to leave the folder.</summary>
    public string? PathFor(string? fileKey)
    {
        if (string.IsNullOrWhiteSpace(fileKey) || fileKey != Path.GetFileName(fileKey))
        {
            return null;
        }
        string full = Path.GetFullPath(Path.Combine(Root, fileKey));
        return full.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? full : null;
    }

    public async Task<string> SaveAsync(IFormFile file, string extension)
    {
        string key = Guid.NewGuid().ToString("N") + extension.ToLowerInvariant();
        await using FileStream stream = new(Path.Combine(Root, key), FileMode.CreateNew);
        await file.CopyToAsync(stream);
        return key;
    }

    public void Delete(string? fileKey)
    {
        string? path = PathFor(fileKey);
        if (path != null && File.Exists(path))
        {
            File.Delete(path);
        }
    }
}

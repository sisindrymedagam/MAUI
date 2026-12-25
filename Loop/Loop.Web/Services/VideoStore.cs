using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace Loop.Web.Services;

/// <summary>
/// Where finished (converted) videos live. Chosen by configuration: Storage:Provider = FileSystem (default) or AzureBlob.
/// Uploads and FFmpeg always work in the local VideoStorage folder; only the finished file goes through this store.
/// </summary>
public interface IVideoStore
{
    /// <summary>Stores a finished local file under the key, then removes the local file.</summary>
    Task PutAsync(string key, string localPath, CancellationToken ct = default);

    /// <summary>Opens a seekable stream, or null if the key is missing.</summary>
    Task<Stream?> OpenAsync(string? key, CancellationToken ct = default);

    Task DeleteAsync(string? key, CancellationToken ct = default);
}

public class FileVideoStore(VideoStorage storage) : IVideoStore
{
    public Task PutAsync(string key, string localPath, CancellationToken ct = default)
    {
        string? target = storage.PathFor(key) ?? throw new ArgumentException("Bad key.", nameof(key));
        if (!string.Equals(Path.GetFullPath(localPath), target, StringComparison.Ordinal))
        {
            File.Move(localPath, target, overwrite: true);
        }
        return Task.CompletedTask;
    }

    public Task<Stream?> OpenAsync(string? key, CancellationToken ct = default)
    {
        string? path = storage.PathFor(key);
        Stream? stream = path != null && File.Exists(path)
            ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan)
            : null;
        return Task.FromResult(stream);
    }

    public Task DeleteAsync(string? key, CancellationToken ct = default)
    {
        storage.Delete(key);
        return Task.CompletedTask;
    }
}

/// <summary>Private Azure Blob container. Files are still only served through MediaController, never by public URL.</summary>
public class AzureBlobVideoStore : IVideoStore
{
    private readonly BlobContainerClient _container;

    public AzureBlobVideoStore(IConfiguration configuration)
    {
        string connection = configuration["Storage:AzureBlob:ConnectionString"] ?? "";
        string name = configuration["Storage:AzureBlob:Container"] ?? "loop-videos";
        if (string.IsNullOrWhiteSpace(connection))
        {
            throw new InvalidOperationException("Storage:Provider is AzureBlob but Storage:AzureBlob:ConnectionString is not set. Put it in the environment, not in the repository.");
        }
        _container = new BlobContainerClient(connection, name);
        _container.CreateIfNotExists(PublicAccessType.None);
    }

    private static bool Safe(string? key) => !string.IsNullOrWhiteSpace(key) && key == Path.GetFileName(key);

    public async Task PutAsync(string key, string localPath, CancellationToken ct = default)
    {
        if (!Safe(key)) throw new ArgumentException("Bad key.", nameof(key));
        await _container.GetBlobClient(key).UploadAsync(localPath, new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = "video/mp4" }
        }, ct);
        File.Delete(localPath);
    }

    public async Task<Stream?> OpenAsync(string? key, CancellationToken ct = default)
    {
        if (!Safe(key)) return null;
        try { return await _container.GetBlobClient(key!).OpenReadAsync(cancellationToken: ct); }
        catch (RequestFailedException e) when (e.Status == 404) { return null; }
    }

    public async Task DeleteAsync(string? key, CancellationToken ct = default)
    {
        if (!Safe(key)) return;
        await _container.GetBlobClient(key!).DeleteIfExistsAsync(cancellationToken: ct);
    }
}

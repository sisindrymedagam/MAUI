using Loop.Web.Data;
using Loop.Web.Entities;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;
using System.Globalization;

namespace Loop.Web.Services;

public record ConversionResult(bool Ok, int Seconds, string? Reason);

public interface IVideoConverter
{
    Task<ConversionResult> ConvertAsync(string input, string output, int maxSeconds, CancellationToken ct);
}

/// <summary>
/// FFmpeg to H.264 + AAC MP4, at most 1080x1920 and 30 fps, with location and other metadata removed.
/// Paths are passed as separate arguments, never through a shell string.
/// </summary>
public class FfmpegConverter(IConfiguration configuration) : IVideoConverter
{
    private string Ffmpeg => configuration["Ffmpeg:Path"] ?? "ffmpeg";
    private string Ffprobe => configuration["Ffmpeg:ProbePath"] ?? "ffprobe";

    public async Task<ConversionResult> ConvertAsync(string input, string output, int maxSeconds, CancellationToken ct)
    {
        try
        {
            (int code, string text) = await RunAsync(Ffprobe,
                ["-v", "error", "-show_entries", "format=duration", "-of", "default=nw=1:nk=1", input], ct);
            if (code != 0 || !double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds))
                return new ConversionResult(false, 0, "That file isn't a video we can read.");
            if (seconds > maxSeconds)
                return new ConversionResult(false, 0, $"Too long. The limit is {maxSeconds / 60.0:0.#} minutes for this kind of video.");

            (code, _) = await RunAsync(Ffmpeg,
            [
                "-y", "-v", "error", "-i", input,
                "-map_metadata", "-1", "-map_chapters", "-1",
                "-vf", "scale='min(1080,iw)':'min(1920,ih)':force_original_aspect_ratio=decrease:force_divisible_by=2,fps=30",
                "-c:v", "libx264", "-preset", "veryfast", "-crf", "23", "-pix_fmt", "yuv420p",
                "-c:a", "aac", "-b:a", "128k", "-movflags", "+faststart", "-f", "mp4", output
            ], ct);
            return code == 0
                ? new ConversionResult(true, (int)Math.Ceiling(seconds), null)
                : new ConversionResult(false, 0, "We couldn't convert that video.");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return new ConversionResult(false, 0, "The video converter isn't installed on this server.");
        }
    }

    private static async Task<(int Code, string Output)> RunAsync(string exe, string[] args, CancellationToken ct)
    {
        ProcessStartInfo psi = new(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string a in args) psi.ArgumentList.Add(a);
        using Process p = Process.Start(psi)!;
        Task<string> stdout = p.StandardOutput.ReadToEndAsync(ct);
        _ = p.StandardError.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        return (p.ExitCode, await stdout);
    }
}

/// <summary>Converts one upload at a time. Unfinished ones are still marked Converting after a restart, so they run again.</summary>
public class ConversionWorker(IServiceScopeFactory scopes, ILogger<ConversionWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using IServiceScope scope = scopes.CreateScope();
                bool worked = await ConversionRunner.RunNextAsync(scope.ServiceProvider, stoppingToken);
                if (worked) continue;
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                log.LogError(ex, "Conversion pass failed");
            }
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken).ConfigureAwait(false);
        }
    }
}

public static class ConversionRunner
{
    public const int LoopMaxSeconds = 180;
    public const int StepMaxSeconds = 60;

    /// <summary>Returns true if a video was handled.</summary>
    public static async Task<bool> RunNextAsync(IServiceProvider sp, CancellationToken ct)
    {
        ApplicationDbContext db = sp.GetRequiredService<ApplicationDbContext>();
        VideoStorage storage = sp.GetRequiredService<VideoStorage>();
        IVideoStore store = sp.GetRequiredService<IVideoStore>();
        IVideoConverter converter = sp.GetRequiredService<IVideoConverter>();

        Short? video = await db.Shorts.Where(s => s.Status == VideoStatus.Converting && s.SourceKey != null).OrderBy(s => s.Id).FirstOrDefaultAsync(ct);
        if (video == null) return false;

        string source = Path.Combine(storage.Incoming, Path.GetFileName(video.SourceKey!));
        string key = Guid.NewGuid().ToString("N") + ".mp4";
        string output = Path.Combine(storage.Incoming, key + ".out");

        ConversionResult result = File.Exists(source)
            ? await converter.ConvertAsync(source, output, video.Purpose == "Step" ? StepMaxSeconds : LoopMaxSeconds, ct)
            : new ConversionResult(false, 0, "The upload went missing.");

        string? oldKey = video.FileKey;
        long size = result.Ok ? new FileInfo(output).Length : 0;
        if (result.Ok)
        {
            try { await store.PutAsync(key, output, ct); }
            catch (Exception) { result = new ConversionResult(false, 0, "The video could not be saved. Try again."); }
        }
        if (result.Ok)
        {
            video.FileKey = key;
            video.Size = size;
            video.Seconds = result.Seconds;
            video.Type = "video/mp4";
            video.Status = VideoStatus.Ready;
            video.FailureReason = null;
            if (oldKey != null) video.Version++;
        }
        else
        {
            if (File.Exists(output)) File.Delete(output);
            // A failed replacement keeps the old file playing
            video.Status = oldKey != null ? VideoStatus.Ready : VideoStatus.Failed;
            video.FailureReason = result.Reason;
        }
        if (File.Exists(source)) File.Delete(source);
        video.SourceKey = null;
        await db.SaveChangesAsync(ct);
        if (result.Ok && oldKey != null) await store.DeleteAsync(oldKey, ct);

        await TouchLessonsAsync(db, video.Id, ct);
        return true;
    }

    /// <summary>A step video changed state, so phones need to hear about its lessons again.</summary>
    public static async Task TouchLessonsAsync(ApplicationDbContext db, int shortId, CancellationToken ct = default)
    {
        int[] lessonIds = await db.LessonSteps.Where(s => s.ShortId == shortId).Select(s => s.LessonId).Distinct().ToArrayAsync(ct);
        foreach (Lesson l in await db.Lessons.Where(l => lessonIds.Contains(l.Id)).ToListAsync(ct))
            db.Entry(l).State = EntityState.Modified;
        await db.SaveChangesAsync(ct);
    }
}

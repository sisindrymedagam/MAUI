using Loop.Core;
using Loop.MAUI.Models;

namespace Loop.MAUI.Services;

public enum SyncStatus { Success, SignInRequired, Offline, Failed }

public record SyncResult(SyncStatus Status)
{
    public string? Message => Status switch
    {
        SyncStatus.SignInRequired => Messages.SessionExpired,
        SyncStatus.Offline or SyncStatus.Failed => Messages.UpdateFailed,
        _ => null
    };
}

/// <summary>
/// One sync: send what this phone owes (limits, minutes, progress), read the child's profile, then pull changes by number.
/// Save order: store the changes, download the files, only then save the new number.
/// A failure at any point deletes nothing and is safe to repeat.
/// </summary>
public class SyncEngine(ServerClient server, Store store, Downloads downloads, Session session)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    public event Action? Finished;

    public DateTime? LastSyncUtc => DateTime.TryParse(Prefs.Get(Keys.LastSyncUtc), null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime d) ? d.ToUniversalTime() : null;

    private bool LimitsDirty { get => Prefs.Get("limits_dirty") == "1"; set => Prefs.Set("limits_dirty", value ? "1" : null); }
    public void MarkLimitsChanged() => LimitsDirty = true;

    /// <summary>Sends a limit change at once if online; otherwise it is sent at the next sync.</summary>
    public async Task<bool> PushLimitsAsync()
    {
        LimitsDirty = true;
        if (session.ChildId == 0) return false;
        ApiResult<ChildDto> sent = await server.SetLimitsAsync(session.ChildId, session.Limits.ShownLoop, session.Limits.ShownLearn);
        if (sent.Ok) LimitsDirty = false;
        return sent.Ok;
    }

    public async Task<SyncResult> SyncAsync(bool force = false)
    {
        if (!await _gate.WaitAsync(0)) return new SyncResult(SyncStatus.Failed);
        try
        {
            SyncResult result = await RunAsync(force);
            Prefs.Set(Keys.SyncFailedNote, result.Status == SyncStatus.Success ? null : result.Status.ToString());
            return result;
        }
        finally { _gate.Release(); Finished?.Invoke(); }
    }

    private async Task<SyncResult> RunAsync(bool force)
    {
        if (!await server.HasSessionAsync()) return new SyncResult(SyncStatus.SignInRequired);

        // 1. what this phone owes the server
        if (session.ChildId != 0)
        {
            if (LimitsDirty)
            {
                ApiResult<ChildDto> sent = await server.SetLimitsAsync(session.ChildId, session.Limits.ShownLoop, session.Limits.ShownLearn);
                if (sent.Ok) LimitsDirty = false;
                else if (Fail(sent.Outcome) is { } f) return f;
            }
            await SendUsageAsync();
            foreach (ProgressRow p in (await store.ProgressAsync()).Where(p => p.Unsent))
            {
                ApiResult<object> r = await server.ProgressAsync(session.ChildId, p.LessonId, p.LastStep, p.Finished);
                if (r.Ok) await store.MarkProgressSentAsync(p.LessonId);
                else if (r.Outcome is Outcome.Offline or Outcome.SignInRequired) return new SyncResult(Map(r.Outcome));
            }
        }

        // 2. the child's profile, limits and minutes used today (before anything is played)
        ApiResult<ChildrenDto> kids = await server.ChildrenAsync();
        if (!kids.Ok) return new SyncResult(Map(kids.Outcome));
        if (!string.IsNullOrEmpty(kids.Value!.TimeZone)) Prefs.Set(Keys.FamilyTimeZone, kids.Value.TimeZone);
        ChildDto? mine = kids.Value.Children.FirstOrDefault(c => c.Id == session.ChildId);
        if (mine != null)
        {
            session.ApplyChild(mine);
            await store.MergeProgressAsync(mine.Progress);
        }

        // 3. changes by number
        long after = force ? 0 : (long.TryParse(Prefs.Get(Keys.LastChange), out long a) ? a : 0);
        List<VideoDto> wanted = [];
        long next = after;
        while (true)
        {
            ApiResult<SyncDto> page = await server.SyncAsync(next);
            if (!page.Ok) return new SyncResult(Map(page.Outcome));
            await store.ApplyAsync(page.Value!);
            next = page.Value!.Next;
            if (!page.Value.More) break;
        }

        // 4. download everything we should have. A failure here leaves the saved files alone and the number unsaved.
        List<VideoRow> videos = await store.VideosAsync();
        HashSet<int> loopIds = (await store.LoopFor(session.ChildId)).Select(l => l.Video.Id).ToHashSet();
        long loopBytes = 0;
        bool allDownloaded = true;
        // lesson steps first (they matter more), then the newest Loop videos up to the cap
        HashSet<int> stepIds = (await store.LessonsAsync()).SelectMany(l => l.StepVideoIds).ToHashSet();
        foreach (VideoRow v in videos.Where(v => stepIds.Contains(v.Id)).OrderBy(v => v.Id))
            if (!await downloads.EnsureAsync(v.Id, v.Version, v.Url)) allDownloaded = false;
        foreach (VideoRow v in videos.Where(v => loopIds.Contains(v.Id) && !stepIds.Contains(v.Id)).OrderByDescending(v => v.Id))
        {
            if (loopBytes + v.Bytes > Downloads.LoopCapBytes) continue;
            loopBytes += v.Bytes;
            if (!await downloads.EnsureAsync(v.Id, v.Version, v.Url)) allDownloaded = false;
        }
        if (!allDownloaded) return new SyncResult(SyncStatus.Failed);

        Prefs.Set(Keys.LastChange, next.ToString());
        Prefs.Set(Keys.LastSyncUtc, DateTime.UtcNow.ToString("O"));
        Downloads.Prune((await store.VideosAsync()).Select(v => (v.Id, v.Version)));
        return new SyncResult(SyncStatus.Success);
    }

    /// <summary>Sends today's totals. Safe to send twice: the server keeps the highest.</summary>
    public async Task<bool> SendUsageAsync()
    {
        if (session.ChildId == 0 || !await server.HasSessionAsync()) return false;
        ScreenTimeState t = session.Time;
        ApiResult<ChildDto> r = await server.UsageAsync(session.ChildId, t.Day, (int)t.LoopSeconds, (int)t.LearnSeconds);
        if (r.Ok && r.Value != null)
        {
            t.MergeServer(r.Value.UsedLoopSeconds, r.Value.UsedLearnSeconds);
            session.SaveTime();
        }
        return r.Ok;
    }

    private static SyncResult? Fail(Outcome o) => o is Outcome.Offline or Outcome.SignInRequired or Outcome.Failed ? new SyncResult(Map(o)) : null;
    private static SyncStatus Map(Outcome o) => o switch { Outcome.SignInRequired => SyncStatus.SignInRequired, Outcome.Offline => SyncStatus.Offline, _ => SyncStatus.Failed };
}

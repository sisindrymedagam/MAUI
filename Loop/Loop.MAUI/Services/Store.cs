using System.Text.Json;
using Loop.Core;
using Loop.MAUI.Models;
using SQLite;

namespace Loop.MAUI.Services;

public class VideoRow { [PrimaryKey] public int Id { get; set; } public int Version { get; set; } public int Seconds { get; set; } public long Bytes { get; set; } public string Url { get; set; } = ""; }
public class LoopRow { [PrimaryKey] public int VideoId { get; set; } public string ChildIdsJson { get; set; } = "[]"; public string Title { get; set; } = ""; public string AddedBy { get; set; } = ""; public int Order { get; set; } }
public class ChapterRow { [PrimaryKey] public int Id { get; set; } public string Name { get; set; } = ""; public string Info { get; set; } = ""; public int Ord { get; set; } }
public class LessonRow { [PrimaryKey] public int Id { get; set; } public int ChapterId { get; set; } public string Name { get; set; } = ""; public string AgesCsv { get; set; } = ""; public int Minutes { get; set; } public string Materials { get; set; } = ""; public bool NeedsGrownUp { get; set; } }
public class StepRow { [PrimaryKey, AutoIncrement] public int Key { get; set; } [Indexed] public int LessonId { get; set; } public int Ord { get; set; } public int VideoId { get; set; } public string Say { get; set; } = ""; public string? Tip { get; set; } }
public class ProgressRow { [PrimaryKey] public int LessonId { get; set; } public int LastStep { get; set; } public bool Finished { get; set; } public DateTime UpdatedUtc { get; set; } public bool Unsent { get; set; } }

public record StepInfo(int Order, int VideoId, string Say, string? Tip);

/// <summary>Everything saved on the phone. Applying a sync page never removes anything it wasn't told to remove.</summary>
public class Store
{
    private SQLiteAsyncConnection? _db;
    private readonly SemaphoreSlim _init = new(1, 1);

    public static string Path => System.IO.Path.Combine(FileSystem.AppDataDirectory, "loop-v2.db3");

    private async Task<SQLiteAsyncConnection> Db()
    {
        if (_db != null) return _db;
        await _init.WaitAsync();
        try
        {
            if (_db == null)
            {
                SQLiteAsyncConnection c = new(Path, SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);
                await c.CreateTableAsync<VideoRow>();
                await c.CreateTableAsync<LoopRow>();
                await c.CreateTableAsync<ChapterRow>();
                await c.CreateTableAsync<LessonRow>();
                await c.CreateTableAsync<StepRow>();
                await c.CreateTableAsync<ProgressRow>();
                _db = c;
            }
            return _db;
        }
        finally { _init.Release(); }
    }

    public async Task ApplyAsync(SyncDto page)
    {
        SQLiteAsyncConnection db = await Db();
        await db.RunInTransactionAsync(t =>
        {
            foreach (VideoDto v in page.Videos) t.InsertOrReplace(new VideoRow { Id = v.Id, Version = v.Version, Seconds = v.Seconds, Bytes = v.Bytes, Url = v.Url });
            foreach (LoopItemDto l in page.Loop)
                t.InsertOrReplace(new LoopRow { VideoId = l.VideoId, ChildIdsJson = JsonSerializer.Serialize(l.ChildIds), Title = l.Title, AddedBy = l.AddedBy });
            foreach (ChapterDto c in page.Chapters) t.InsertOrReplace(new ChapterRow { Id = c.Id, Name = c.Name, Info = c.Info, Ord = c.Order });
            foreach (LessonDto l in page.Lessons)
            {
                t.InsertOrReplace(new LessonRow { Id = l.Id, ChapterId = l.ChapterId, Name = l.Name, AgesCsv = string.Join(',', l.Ages), Minutes = l.Minutes, Materials = l.Materials, NeedsGrownUp = l.NeedsGrownUp });
                t.Execute("DELETE FROM StepRow WHERE LessonId = ?", l.Id);
                foreach (StepDto s in l.Steps) t.Insert(new StepRow { LessonId = l.Id, Ord = s.Order, VideoId = s.VideoId, Say = s.Say, Tip = s.Tip });
            }
            foreach (DeletedDto d in page.Deleted)
            {
                switch (d.Type)
                {
                    case "video": t.Execute("DELETE FROM VideoRow WHERE Id = ?", d.Id); t.Execute("DELETE FROM LoopRow WHERE VideoId = ?", d.Id); break;
                    case "lesson": t.Execute("DELETE FROM LessonRow WHERE Id = ?", d.Id); t.Execute("DELETE FROM StepRow WHERE LessonId = ?", d.Id); break;
                    case "chapter": t.Execute("DELETE FROM ChapterRow WHERE Id = ?", d.Id); break;
                }
            }
        });
    }

    public async Task<List<VideoRow>> VideosAsync() => await (await Db()).Table<VideoRow>().ToListAsync();
    public async Task<List<ChapterRow>> ChaptersAsync() => (await (await Db()).Table<ChapterRow>().ToListAsync()).OrderBy(c => c.Ord).ThenBy(c => c.Id).ToList();

    /// <summary>Loop items for this child (none ticked means every child).</summary>
    public async Task<List<(LoopRow Item, VideoRow Video)>> LoopFor(int childId)
    {
        SQLiteAsyncConnection db = await Db();
        Dictionary<int, VideoRow> videos = (await db.Table<VideoRow>().ToListAsync()).ToDictionary(v => v.Id);
        List<(LoopRow, VideoRow)> list = [];
        foreach (LoopRow l in await db.Table<LoopRow>().ToListAsync())
        {
            int[] kids = JsonSerializer.Deserialize<int[]>(l.ChildIdsJson) ?? [];
            if ((kids.Length == 0 || kids.Contains(childId)) && videos.TryGetValue(l.VideoId, out VideoRow? v)) list.Add((l, v));
        }
        return list;
    }

    public async Task<List<LessonInfo>> LessonsAsync()
    {
        SQLiteAsyncConnection db = await Db();
        ILookup<int, StepRow> steps = (await db.Table<StepRow>().ToListAsync()).ToLookup(s => s.LessonId);
        return (await db.Table<LessonRow>().ToListAsync()).OrderBy(l => l.Id).Select(l => new LessonInfo(
            l.Id, l.ChapterId, l.Name, l.AgesCsv.Split(',', StringSplitOptions.RemoveEmptyEntries), l.Minutes, l.Materials, l.NeedsGrownUp,
            steps[l.Id].OrderBy(s => s.Ord).Select(s => s.VideoId).ToArray())).ToList();
    }

    public async Task<List<StepInfo>> StepsAsync(int lessonId) =>
        (await (await Db()).Table<StepRow>().Where(s => s.LessonId == lessonId).ToListAsync()).OrderBy(s => s.Ord)
        .Select(s => new StepInfo(s.Ord, s.VideoId, s.Say, s.Tip)).ToList();

    public async Task<List<ProgressRow>> ProgressAsync() => await (await Db()).Table<ProgressRow>().ToListAsync();

    public async Task SaveProgressAsync(int lessonId, int lastStep, bool finished, bool unsent = true)
    {
        await (await Db()).InsertOrReplaceAsync(new ProgressRow { LessonId = lessonId, LastStep = lastStep, Finished = finished, UpdatedUtc = DateTime.UtcNow, Unsent = unsent });
    }

    /// <summary>Server progress joins the phone's: the further step wins, and finished stays finished.</summary>
    public async Task MergeProgressAsync(IEnumerable<ProgressDto> server)
    {
        SQLiteAsyncConnection db = await Db();
        Dictionary<int, ProgressRow> mine = (await db.Table<ProgressRow>().ToListAsync()).ToDictionary(p => p.LessonId);
        foreach (ProgressDto s in server)
        {
            if (mine.TryGetValue(s.LessonId, out ProgressRow? m) && (m.Unsent || m.Finished || m.LastStep >= s.LastStep)) continue;
            await db.InsertOrReplaceAsync(new ProgressRow { LessonId = s.LessonId, LastStep = s.LastStep, Finished = s.Finished, UpdatedUtc = DateTime.UtcNow, Unsent = false });
        }
    }

    public async Task MarkProgressSentAsync(int lessonId)
    {
        SQLiteAsyncConnection db = await Db();
        ProgressRow? p = await db.FindAsync<ProgressRow>(lessonId);
        if (p != null) { p.Unsent = false; await db.UpdateAsync(p); }
    }

    /// <summary>Removes saved videos and lessons (sign out, full reset). Progress stays unless asked.</summary>
    public async Task EraseContentAsync(bool includeProgress)
    {
        SQLiteAsyncConnection db = await Db();
        await db.RunInTransactionAsync(t =>
        {
            foreach (string table in new[] { "VideoRow", "LoopRow", "ChapterRow", "LessonRow", "StepRow" }) t.Execute($"DELETE FROM {table}");
            if (includeProgress) t.Execute("DELETE FROM ProgressRow");
        });
    }
}

using Loop.Web.Data;
using Loop.Web.Entities;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Loop.Web.Services;

/// <summary>
/// Installs the starter chapters and lessons from Content/starter-pack.json, and any filmed step videos found in
/// Content/starter. Safe to run at every start: rows that already match are left alone, so phones hear only about real changes.
/// </summary>
public class StarterPack(ApplicationDbContext db, VideoStorage storage, IWebHostEnvironment env, ILogger<StarterPack> log)
{
    private record StepJson(string Say, string? Tip, string Video);
    private record LessonJson(string Key, string Chapter, string Name, string[] Ages, bool NeedsGrownUp, int Minutes, string Materials, StepJson[] Steps);
    private record ChapterJson(string Name, string Info, int Order);
    private record PackJson(int Version, ChapterJson[] Chapters, LessonJson[] Lessons);

    public async Task InstallAsync()
    {
        string file = Path.Combine(env.ContentRootPath, "Content", "starter-pack.json");
        if (!File.Exists(file)) return;
        PackJson? pack = JsonSerializer.Deserialize<PackJson>(File.ReadAllText(file), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (pack == null) return;

        // Starter videos belong to the first family; every family can watch them through starter lessons
        int? ownerFamily = await db.Families.OrderBy(f => f.Id).Select(f => (int?)f.Id).FirstOrDefaultAsync();
        if (ownerFamily == null || !await db.Users.AnyAsync()) return;

        Dictionary<string, Chapter> chapters = [];
        foreach (ChapterJson c in pack.Chapters)
        {
            Chapter? row = await db.Chapters.FirstOrDefaultAsync(x => x.FamilyId == null && x.Name == c.Name);
            if (row == null) { row = new Chapter { Name = c.Name, Info = c.Info, Order = c.Order }; db.Chapters.Add(row); }
            else if (row.Info != c.Info || row.Order != c.Order) { row.Info = c.Info; row.Order = c.Order; }
            chapters[c.Name] = row;
        }
        await db.SaveChangesAsync();

        string videoDir = Path.Combine(env.ContentRootPath, "Content", "starter");
        foreach (LessonJson l in pack.Lessons)
        {
            Lesson? lesson = await db.Lessons.FirstOrDefaultAsync(x => x.FamilyId == null && x.PackKey == l.Key);
            int chapterId = chapters[l.Chapter].Id;
            bool isNew = lesson == null;
            if (lesson == null) { lesson = new Lesson { PackKey = l.Key }; db.Lessons.Add(lesson); }
            if (isNew || lesson.ChapterId != chapterId || lesson.Name != l.Name || lesson.Minutes != l.Minutes || lesson.Materials != l.Materials || lesson.NeedsGrownUp != l.NeedsGrownUp)
            {
                lesson.ChapterId = chapterId; lesson.Name = l.Name; lesson.Minutes = l.Minutes; lesson.Materials = l.Materials; lesson.NeedsGrownUp = l.NeedsGrownUp;
            }
            await db.SaveChangesAsync();

            bool changed = false;
            List<LessonStep> existing = await db.LessonSteps.Where(s => s.LessonId == lesson.Id).OrderBy(s => s.Order).ToListAsync();
            for (int i = 0; i < l.Steps.Length; i++)
            {
                StepJson sj = l.Steps[i];
                LessonStep? step = existing.FirstOrDefault(s => s.Order == i + 1);
                if (step == null) { step = new LessonStep { LessonId = lesson.Id, Order = i + 1 }; db.LessonSteps.Add(step); changed = true; }
                if (step.Instruction != sj.Say || step.Tip != sj.Tip) { step.Instruction = sj.Say; step.Tip = sj.Tip; changed = true; }

                string name = "starter:" + sj.Video;
                Short? video = await db.Shorts.FirstOrDefaultAsync(s => s.FamilyId == ownerFamily && s.Name == name);
                string path = Path.Combine(videoDir, sj.Video);
                if (video == null && File.Exists(path))
                {
                    string source = Guid.NewGuid().ToString("N") + ".src";
                    File.Copy(path, Path.Combine(storage.Incoming, source));
                    video = new Short
                    {
                        FamilyId = ownerFamily.Value, Name = name, Type = "video/mp4", URL = "private", Purpose = "Step",
                        Status = VideoStatus.Converting, SourceKey = source, Size = new FileInfo(path).Length, CreatedOn = DateTime.UtcNow, CreatedBy = "Starter pack"
                    };
                    db.Shorts.Add(video);
                    await db.SaveChangesAsync();
                    log.LogInformation("Queued starter video {Video}", sj.Video);
                }
                if (video != null && step.ShortId != video.Id) { step.ShortId = video.Id; changed = true; }
            }
            // Ages
            List<string> ages = await db.LessonAges.Where(a => a.LessonId == lesson.Id).Select(a => a.AgeGroup).ToListAsync();
            foreach (string a in l.Ages.Except(ages)) { db.LessonAges.Add(new LessonAge { LessonId = lesson.Id, AgeGroup = a }); changed = true; }
            if (changed) db.Entry(lesson).State = EntityState.Modified;
            await db.SaveChangesAsync();
        }
    }
}

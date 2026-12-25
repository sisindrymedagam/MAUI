using Loop.Web.Data;
using Loop.Web.Entities;
using Loop.Web.Enums;
using Loop.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace Loop.Web.Services;

/// <summary>Builds the answer to GET /api/v1/sync for one family.</summary>
public class SyncBuilder(ApplicationDbContext db)
{
    public const int PageSize = 200;

    private record Change(long Number, Action<SyncV1> Apply);

    public async Task<SyncV1> BuildAsync(int familyId, long after, string baseUrl)
    {
        List<Change> changes = [];

        // Videos
        List<Short> shorts = await db.Shorts.AsNoTracking()
            .Where(s => s.FamilyId == familyId && s.ChangeNumber > after)
            .OrderBy(s => s.ChangeNumber).Take(PageSize + 1).ToListAsync();
        Dictionary<int, int[]> audience = [];
        int[] shortIds = shorts.Select(s => s.Id).ToArray();
        foreach (var g in (await db.LoopVideoChildren.AsNoTracking().Where(x => shortIds.Contains(x.ShortId)).ToListAsync()).GroupBy(x => x.ShortId))
            audience[g.Key] = g.Select(x => x.ChildId).ToArray();
        foreach (Short s in shorts)
        {
            Short v = s;
            changes.Add(new Change(v.ChangeNumber, r =>
            {
                if (v.Status != VideoStatus.Ready || v.FileKey == null)
                {
                    r.Deleted.Add(new DeletedV1("video", v.Id));
                    return;
                }
                r.Videos.Add(new VideoV1(v.Id, v.Version, v.Seconds, v.Size, $"{baseUrl}/media/{v.Id}"));
                if (v.Purpose == "Loop")
                    r.Loop.Add(new LoopItemV1(v.Id, audience.GetValueOrDefault(v.Id, []), v.Name, v.CreatedBy ?? ""));
            }));
        }

        // Chapters (the family's own and the starter ones)
        foreach (Chapter c in await db.Chapters.AsNoTracking()
            .Where(c => (c.FamilyId == familyId || c.FamilyId == null) && c.ChangeNumber > after)
            .OrderBy(c => c.ChangeNumber).Take(PageSize + 1).ToListAsync())
        {
            Chapter ch = c;
            changes.Add(new Change(ch.ChangeNumber, r => r.Chapters.Add(new ChapterV1(ch.Id, ch.Name, ch.Info, ch.Order))));
        }

        // Lessons: only if switched on, with 2 or 3 steps that are all Ready
        List<Lesson> lessons = await db.Lessons.AsNoTracking()
            .Where(l => (l.FamilyId == familyId || l.FamilyId == null) && l.ChangeNumber > after)
            .OrderBy(l => l.ChangeNumber).Take(PageSize + 1).ToListAsync();
        int[] lessonIds = lessons.Select(l => l.Id).ToArray();
        ILookup<int, LessonStep> steps = (await db.LessonSteps.AsNoTracking().Where(s => lessonIds.Contains(s.LessonId)).ToListAsync()).ToLookup(s => s.LessonId);
        ILookup<int, string> ages = (await db.LessonAges.AsNoTracking().Where(a => lessonIds.Contains(a.LessonId)).ToListAsync()).ToLookup(a => a.LessonId, a => a.AgeGroup);
        int[] stepVideoIds = steps.SelectMany(g => g).Where(s => s.ShortId != null).Select(s => s.ShortId!.Value).Distinct().ToArray();
        HashSet<int> ready = (await db.Shorts.AsNoTracking()
            .Where(s => stepVideoIds.Contains(s.Id) && s.Status == VideoStatus.Ready && s.FileKey != null).Select(s => s.Id).ToListAsync()).ToHashSet();
        HashSet<int> hidden = (await db.HiddenLessons.AsNoTracking().Where(h => h.FamilyId == familyId && lessonIds.Contains(h.LessonId)).Select(h => h.LessonId).ToListAsync()).ToHashSet();
        foreach (Lesson l in lessons)
        {
            Lesson lesson = l;
            LessonStep[] ordered = steps[lesson.Id].OrderBy(s => s.Order).ToArray();
            bool available = lesson.Enabled && !hidden.Contains(lesson.Id) && ordered.Length is 2 or 3 && ordered.All(s => s.ShortId != null && ready.Contains(s.ShortId.Value));
            changes.Add(new Change(lesson.ChangeNumber, r =>
            {
                if (!available) { r.Deleted.Add(new DeletedV1("lesson", lesson.Id)); return; }
                r.Lessons.Add(new LessonV1(lesson.Id, lesson.ChapterId, lesson.Name, ages[lesson.Id].ToArray(), lesson.Minutes,
                    lesson.Materials, lesson.NeedsGrownUp,
                    ordered.Select((s, i) => new StepV1(i + 1, s.ShortId!.Value, s.Instruction, s.Tip)).ToArray()));
            }));
        }

        // Deletions
        foreach (DeletedContent d in await db.DeletedContents.AsNoTracking()
            .Where(d => d.FamilyId == familyId && d.ChangeNumber > after)
            .OrderBy(d => d.ChangeNumber).Take(PageSize + 1).ToListAsync())
        {
            DeletedContent del = d;
            string? type = del.Type switch { ContentTypeEnum.Short => "video", ContentTypeEnum.Lesson => "lesson", ContentTypeEnum.Chapter => "chapter", _ => null };
            if (type != null) changes.Add(new Change(del.ChangeNumber, r => r.Deleted.Add(new DeletedV1(type, del.DeletedContentId))));
        }

        List<Change> page = changes.OrderBy(c => c.Number).Take(PageSize).ToList();
        SyncV1 result = new() { Next = page.Count > 0 ? page[^1].Number : after, More = changes.Count > PageSize };
        foreach (Change c in page) c.Apply(result);
        return result;
    }
}

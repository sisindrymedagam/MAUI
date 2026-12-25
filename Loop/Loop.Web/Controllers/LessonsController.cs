using Loop.Web.Data;
using Loop.Web.Entities;
using Loop.Web.Enums;
using Loop.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Loop.Web.Controllers;

/// <summary>Lessons portal page. Starter lessons are read-only: hide or copy them.</summary>
[Authorize]
public class LessonsController(ApplicationDbContext db) : Controller
{
    public class StepForm { public int? ShortId { get; set; } public string Instruction { get; set; } = ""; public string? Tip { get; set; } }
    public class LessonForm
    {
        public int Id { get; set; }
        public int ChapterId { get; set; }
        public string Name { get; set; } = "";
        public int Minutes { get; set; } = 5;
        public string Materials { get; set; } = "";
        public bool NeedsGrownUp { get; set; }
        public bool Enabled { get; set; } = true;
        public string[] Ages { get; set; } = [];
        public List<StepForm> Steps { get; set; } = [];
    }

    private IQueryable<Lesson> Visible() { int fid = User.FamilyId(); return db.Lessons.Where(l => l.FamilyId == fid || l.FamilyId == null); }

    public async Task<IActionResult> Index()
    {
        int fid = User.FamilyId();
        ViewBag.Chapters = await db.Chapters.AsNoTracking().Where(c => c.FamilyId == fid || c.FamilyId == null).OrderBy(c => c.Order).ThenBy(c => c.Id).ToListAsync();
        ViewBag.Lessons = await Visible().AsNoTracking().OrderBy(l => l.Id).ToListAsync();
        ViewBag.Ages = (await db.LessonAges.AsNoTracking().ToListAsync()).ToLookup(a => a.LessonId, a => a.AgeGroup);
        var counts = await db.LessonSteps.AsNoTracking().GroupBy(s => s.LessonId).Select(g => new { g.Key, N = g.Count(), Ready = g.Count(s => db.Shorts.Any(v => v.Id == s.ShortId && v.Status == VideoStatus.Ready)) }).ToListAsync();
        ViewBag.Hidden = (await db.HiddenLessons.AsNoTracking().Where(h => h.FamilyId == fid).Select(h => h.LessonId).ToListAsync()).ToHashSet();
        ViewBag.Steps = counts.ToDictionary(x => x.Key, x => (x.N, x.Ready));
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddChapter(string name, string? info)
    {
        if (!string.IsNullOrWhiteSpace(name))
        {
            int fid = User.FamilyId();
            int order = (await db.Chapters.Where(c => c.FamilyId == fid).MaxAsync(c => (int?)c.Order) ?? 100) + 1;
            db.Chapters.Add(new Chapter { FamilyId = fid, Name = name.Trim(), Info = info?.Trim() ?? "", Order = order });
            await db.SaveChangesAsync();
        }
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int? id)
    {
        int fid = User.FamilyId();
        await FillAsync();
        if (id == null) return View(new LessonForm { Steps = [new(), new()] });
        Lesson? l = await Visible().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (l == null) return NotFound();
        ViewBag.ReadOnly = l.FamilyId == null;
        var steps = await db.LessonSteps.AsNoTracking().Where(s => s.LessonId == l.Id).OrderBy(s => s.Order).ToListAsync();
        return View(new LessonForm
        {
            Id = l.Id, ChapterId = l.ChapterId, Name = l.Name, Minutes = l.Minutes, Materials = l.Materials, NeedsGrownUp = l.NeedsGrownUp, Enabled = l.Enabled,
            Ages = await db.LessonAges.Where(a => a.LessonId == l.Id).Select(a => a.AgeGroup).ToArrayAsync(),
            Steps = steps.Select(s => new StepForm { ShortId = s.ShortId, Instruction = s.Instruction, Tip = s.Tip }).ToList()
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(LessonForm form)
    {
        int fid = User.FamilyId();
        form.Steps = form.Steps.Where(s => s.ShortId != null || !string.IsNullOrWhiteSpace(s.Instruction)).ToList();
        if (string.IsNullOrWhiteSpace(form.Name)) ModelState.AddModelError(nameof(form.Name), "Give the lesson a name.");
        if (form.Steps.Count is < 2 or > 3) ModelState.AddModelError("Steps", "A lesson has 2 or 3 steps.");
        if (form.Steps.Any(s => string.IsNullOrWhiteSpace(s.Instruction))) ModelState.AddModelError("Steps", "Every step needs a sentence that says what to do.");
        if (form.Ages.Length == 0 || form.Ages.Any(a => !AgeGroups.All.Contains(a))) ModelState.AddModelError("Ages", "Pick at least one age group.");
        if (!await db.Chapters.AnyAsync(c => c.Id == form.ChapterId && (c.FamilyId == fid || c.FamilyId == null))) ModelState.AddModelError(nameof(form.ChapterId), "Pick a chapter.");
        // Only this family's step videos
        int[] ids = form.Steps.Where(s => s.ShortId != null).Select(s => s.ShortId!.Value).ToArray();
        if (await db.Shorts.CountAsync(s => ids.Contains(s.Id) && s.FamilyId == fid && s.Purpose == "Step") != ids.Length)
            ModelState.AddModelError("Steps", "Pick a video for each step from your own videos.");
        if (!ModelState.IsValid) { await FillAsync(); return View(form); }

        Lesson lesson;
        if (form.Id == 0)
        {
            lesson = new Lesson { FamilyId = fid };
            db.Lessons.Add(lesson);
        }
        else
        {
            Lesson? existing = await db.Lessons.FirstOrDefaultAsync(l => l.Id == form.Id && l.FamilyId == fid); // starter lessons can't be edited
            if (existing == null) return NotFound();
            lesson = existing;
            db.LessonSteps.RemoveRange(db.LessonSteps.Where(s => s.LessonId == lesson.Id));
            db.LessonAges.RemoveRange(db.LessonAges.Where(a => a.LessonId == lesson.Id));
        }
        lesson.ChapterId = form.ChapterId; lesson.Name = form.Name.Trim(); lesson.Minutes = Math.Clamp(form.Minutes, 1, 60);
        lesson.Materials = form.Materials?.Trim() ?? ""; lesson.NeedsGrownUp = form.NeedsGrownUp; lesson.Enabled = form.Enabled;
        db.Entry(lesson).State = lesson.Id == 0 ? EntityState.Added : EntityState.Modified;
        await db.SaveChangesAsync();

        for (int i = 0; i < form.Steps.Count; i++)
            db.LessonSteps.Add(new LessonStep { LessonId = lesson.Id, Order = i + 1, ShortId = form.Steps[i].ShortId, Instruction = form.Steps[i].Instruction.Trim(), Tip = string.IsNullOrWhiteSpace(form.Steps[i].Tip) ? null : form.Steps[i].Tip!.Trim() });
        foreach (string a in form.Ages.Distinct()) db.LessonAges.Add(new LessonAge { LessonId = lesson.Id, AgeGroup = a });
        db.Entry(lesson).State = EntityState.Modified; // phones re-read the lesson once its steps are saved
        await db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Show or hide any lesson for this family. Starter lessons are hidden by copying the choice into a family override.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id)
    {
        int fid = User.FamilyId();
        Lesson? l = await Visible().FirstOrDefaultAsync(x => x.Id == id);
        if (l == null) return NotFound();
        if (l.FamilyId == null)
        {
            // Starter lessons stay as they are; this family just hides or shows them
            HiddenLesson? h = await db.HiddenLessons.FirstOrDefaultAsync(x => x.FamilyId == fid && x.LessonId == id);
            if (h == null) db.HiddenLessons.Add(new HiddenLesson { FamilyId = fid, LessonId = id }); else db.HiddenLessons.Remove(h);
            db.Entry(l).State = EntityState.Modified;
        }
        else l.Enabled = !l.Enabled;
        await db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Copy a lesson (starter or own) so the parent can change it. The copy starts hidden until its steps are checked.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Copy(int id)
    {
        int fid = User.FamilyId();
        Lesson? src = await Visible().AsNoTracking().FirstOrDefaultAsync(l => l.Id == id);
        if (src == null) return NotFound();
        Lesson copy = new() { FamilyId = fid, ChapterId = src.ChapterId, Name = src.Name + " (copy)", Minutes = src.Minutes, Materials = src.Materials, NeedsGrownUp = src.NeedsGrownUp, Enabled = false };
        db.Lessons.Add(copy);
        await db.SaveChangesAsync();
        foreach (LessonStep s in await db.LessonSteps.AsNoTracking().Where(x => x.LessonId == id).OrderBy(x => x.Order).ToListAsync())
            db.LessonSteps.Add(new LessonStep { LessonId = copy.Id, Order = s.Order, ShortId = s.ShortId, Instruction = s.Instruction, Tip = s.Tip });
        foreach (string a in await db.LessonAges.Where(a => a.LessonId == id).Select(a => a.AgeGroup).ToListAsync())
            db.LessonAges.Add(new LessonAge { LessonId = copy.Id, AgeGroup = a });
        db.Entry(copy).State = EntityState.Modified;
        await db.SaveChangesAsync();
        return RedirectToAction(nameof(Edit), new { id = copy.Id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        int fid = User.FamilyId();
        Lesson? l = await db.Lessons.FirstOrDefaultAsync(x => x.Id == id && x.FamilyId == fid);
        if (l == null) return NotFound();
        db.LessonSteps.RemoveRange(db.LessonSteps.Where(s => s.LessonId == id));
        db.LessonAges.RemoveRange(db.LessonAges.Where(a => a.LessonId == id));
        db.LessonProgresses.RemoveRange(db.LessonProgresses.Where(p => p.LessonId == id));
        db.Lessons.Remove(l);
        db.DeletedContents.Add(new DeletedContent { Type = ContentTypeEnum.Lesson, DeletedContentId = id, FamilyId = fid, DeletedOn = DateTime.UtcNow, DeletedBy = User.Identity?.Name });
        await db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Videos()
    {
        int fid = User.FamilyId();
        return View(await db.Shorts.AsNoTracking().Where(s => s.FamilyId == fid && s.Purpose == "Step").OrderByDescending(s => s.Id).ToListAsync());
    }

    public IActionResult UploadStep() => View();

    private async Task FillAsync()
    {
        int fid = User.FamilyId();
        ViewBag.Chapters = await db.Chapters.AsNoTracking().Where(c => c.FamilyId == fid || c.FamilyId == null).OrderBy(c => c.Order).ToListAsync();
        ViewBag.StepVideos = await db.Shorts.AsNoTracking().Where(s => s.FamilyId == fid && s.Purpose == "Step").OrderByDescending(s => s.Id).ToListAsync();
    }
}

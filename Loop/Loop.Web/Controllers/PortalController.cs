using Loop.Web.Data;
using Loop.Web.Entities;
using Loop.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Loop.Web.Controllers;

[Authorize]
public class ChildrenController(ApplicationDbContext db, Limits limits) : Controller
{
    public class ChildRow
    {
        public Child Child { get; set; } = null!;
        public ScreenLimit Limit { get; set; } = null!;
        public int LoopMinutesUsed { get; set; }
        public int LearnMinutesUsed { get; set; }
    }

    public async Task<IActionResult> Index()
    {
        int fid = User.FamilyId();
        Family family = await db.Families.FindAsync(fid) ?? new Family();
        DateOnly today = limits.Today(family);
        List<ChildRow> rows = [];
        foreach (Child c in await db.Children.Where(c => c.FamilyId == fid).OrderBy(c => c.Id).ToListAsync())
        {
            ScreenLimit l = await limits.ForChildAsync(db, c, family);
            var used = await db.DailyUsages.Where(u => u.ChildId == c.Id && u.Date == today).ToListAsync();
            rows.Add(new ChildRow { Child = c, Limit = l, LoopMinutesUsed = used.Sum(u => u.LoopSeconds) / 60, LearnMinutesUsed = used.Sum(u => u.LearnSeconds) / 60 });
        }
        await db.SaveChangesAsync();
        return View(rows);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(string nickname, string ageGroup)
    {
        if (!string.IsNullOrWhiteSpace(nickname) && nickname.Trim().Length <= 30 && AgeGroups.All.Contains(ageGroup))
        {
            db.Children.Add(new Child { FamilyId = User.FamilyId(), Nickname = nickname.Trim(), AgeGroup = ageGroup });
            await db.SaveChangesAsync();
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(int id, string nickname, string ageGroup, int? loopMinutes, bool loopOff, int learnMinutes)
    {
        int fid = User.FamilyId();
        Child? c = await db.Children.FirstOrDefaultAsync(x => x.Id == id && x.FamilyId == fid);
        if (c == null) return NotFound();
        if (!string.IsNullOrWhiteSpace(nickname) && nickname.Trim().Length <= 30) c.Nickname = nickname.Trim();
        if (AgeGroups.All.Contains(ageGroup)) c.AgeGroup = ageGroup;
        Family family = await db.Families.FindAsync(fid) ?? new Family();
        ScreenLimit l = await limits.ForChildAsync(db, c, family);
        int? loop = loopOff ? null : loopMinutes;
        if (Limits.ValidLoop(loop) && Limits.ValidLearn(learnMinutes))
            limits.Apply(l, family, new Limits.LimitsV1Change(true, loop, learnMinutes));
        else TempData["Error"] = "Loop is Off or 5 to 30 minutes; Learn is 10 to 60, in steps of 5.";
        await db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        int fid = User.FamilyId();
        Child? c = await db.Children.FirstOrDefaultAsync(x => x.Id == id && x.FamilyId == fid);
        if (c == null) return NotFound();
        db.DailyUsages.RemoveRange(db.DailyUsages.Where(u => u.ChildId == id));
        db.LessonProgresses.RemoveRange(db.LessonProgresses.Where(p => p.ChildId == id));
        db.ScreenLimits.RemoveRange(db.ScreenLimits.Where(l => l.ChildId == id));
        db.LoopVideoChildren.RemoveRange(db.LoopVideoChildren.Where(l => l.ChildId == id));
        db.Children.Remove(c);
        await db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }
}

[Authorize]
public class PhonesController(ApplicationDbContext db) : Controller
{
    public async Task<IActionResult> Index()
    {
        int fid = User.FamilyId();
        return View(await db.Devices.AsNoTracking().Where(d => d.FamilyId == fid && d.RevokedOn == null).OrderByDescending(d => d.LastSeen).ToListAsync());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SignOut(int id)
    {
        Device? d = await db.Devices.FirstOrDefaultAsync(x => x.Id == id && x.FamilyId == User.FamilyId());
        if (d == null) return NotFound();
        d.RevokedOn = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }
}

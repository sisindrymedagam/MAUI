using Loop.Web.Data;
using Loop.Web.Entities;
using Loop.Web.Models;
using Loop.Web.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace Loop.Web.Controllers.V1;

[ApiController]
[Route("api/v1")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
public class ChildrenV1Controller(ApplicationDbContext db, Limits limits, TimeProvider time) : ControllerBase
{
    private async Task<Family> FamilyAsync() => await db.Families.FindAsync(User.FamilyId()) ?? new Family();

    [HttpGet("children")]
    public async Task<IActionResult> List()
    {
        Family family = await FamilyAsync();
        DateOnly today = limits.Today(family);
        List<Child> children = await db.Children.Where(c => c.FamilyId == User.FamilyId()).OrderBy(c => c.Id).ToListAsync();
        List<object> result = [];
        foreach (Child c in children)
        {
            result.Add(await ShapeAsync(c, family, today));
        }
        await db.SaveChangesAsync();
        return Ok(new { today = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), timeZone = family.TimeZone, children = result });
    }

    [HttpPost("children")]
    public async Task<IActionResult> Create([FromBody] ChildCreateV1 model)
    {
        string? error = Validate(model.Nickname, model.AgeGroup);
        if (error != null) return BadRequest(new { message = error });
        Family family = await FamilyAsync();
        Child child = new() { FamilyId = User.FamilyId(), Nickname = model.Nickname.Trim(), AgeGroup = model.AgeGroup };
        db.Children.Add(child);
        await db.SaveChangesAsync();
        await limits.ForChildAsync(db, child, family);
        await db.SaveChangesAsync();
        return Ok(await ShapeAsync(child, family, limits.Today(family)));
    }

    [HttpPut("children/{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] ChildUpdateV1 model)
    {
        Child? child = await db.Children.FirstOrDefaultAsync(c => c.Id == id && c.FamilyId == User.FamilyId());
        if (child == null) return NotFound();
        string? error = Validate(model.Nickname, model.AgeGroup);
        if (error != null) return BadRequest(new { message = error });
        child.Nickname = model.Nickname.Trim();
        child.AgeGroup = model.AgeGroup;
        await db.SaveChangesAsync();
        Family family = await FamilyAsync();
        return Ok(await ShapeAsync(child, family, limits.Today(family)));
    }

    [HttpPut("children/{id:int}/limits")]
    public async Task<IActionResult> SetLimits(int id, [FromBody] LimitsV1 model)
    {
        Child? child = await db.Children.FirstOrDefaultAsync(c => c.Id == id && c.FamilyId == User.FamilyId());
        if (child == null) return NotFound();
        bool setLoop = model.LoopOff || model.LoopMinutes != null;
        int? loop = model.LoopOff ? null : model.LoopMinutes;
        if (setLoop && !Limits.ValidLoop(loop)) return BadRequest(new { message = "Loop time is Off, or 5 to 30 minutes." });
        if (model.LearnMinutes != null && !Limits.ValidLearn(model.LearnMinutes.Value))
            return BadRequest(new { message = "Learn time is 10 to 60 minutes." });

        Family family = await FamilyAsync();
        ScreenLimit l = await limits.ForChildAsync(db, child, family);
        limits.Apply(l, family, new Limits.LimitsV1Change(setLoop, loop, model.LearnMinutes));
        await db.SaveChangesAsync();
        return Ok(await ShapeAsync(child, family, limits.Today(family)));
    }

    [HttpPut("usage")]
    public async Task<IActionResult> Usage([FromBody] UsageV1 model)
    {
        Child? child = await db.Children.FirstOrDefaultAsync(c => c.Id == model.ChildId && c.FamilyId == User.FamilyId());
        if (child == null) return NotFound();
        if (!DateOnly.TryParseExact(model.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date))
            return BadRequest(new { message = "Bad date." });
        Family family = await FamilyAsync();
        DateOnly today = limits.Today(family);
        // Only today and yesterday: a phone with a wrong clock can't invent other days
        if (date > today || date < today.AddDays(-1)) return BadRequest(new { message = "Bad date." });
        int device = User.DeviceId();

        DailyUsage? row = await db.DailyUsages.FirstOrDefaultAsync(u => u.ChildId == child.Id && u.DeviceId == device && u.Date == date);
        if (row == null)
        {
            row = new DailyUsage { ChildId = child.Id, DeviceId = device, Date = date };
            db.DailyUsages.Add(row);
        }
        // Totals only go up, so sending twice or out of order does no harm
        row.LoopSeconds = Math.Max(row.LoopSeconds, Math.Clamp(model.LoopSeconds, 0, 86400));
        row.LearnSeconds = Math.Max(row.LearnSeconds, Math.Clamp(model.LearnSeconds, 0, 86400));

        // Keep only what the limit needs: 14 days
        DateOnly cutoff = today.AddDays(-14);
        db.DailyUsages.RemoveRange(await db.DailyUsages.Where(u => u.Date < cutoff).ToListAsync());
        await db.SaveChangesAsync();
        return Ok(await ShapeAsync(child, family, today));
    }

    [HttpPut("progress")]
    public async Task<IActionResult> Progress([FromBody] ProgressV1 model)
    {
        Child? child = await db.Children.FirstOrDefaultAsync(c => c.Id == model.ChildId && c.FamilyId == User.FamilyId());
        int fid = User.FamilyId();
        bool lessonVisible = await db.Lessons.AnyAsync(l => l.Id == model.LessonId && (l.FamilyId == fid || l.FamilyId == null));
        if (child == null || !lessonVisible) return NotFound();

        LessonProgress? p = await db.LessonProgresses.FirstOrDefaultAsync(x => x.ChildId == child.Id && x.LessonId == model.LessonId);
        if (p == null)
        {
            p = new LessonProgress { ChildId = child.Id, LessonId = model.LessonId };
            db.LessonProgresses.Add(p);
        }
        p.LastStep = Math.Clamp(model.LastStep, 0, 3);
        p.FinishedOn = model.Finished ? time.GetUtcNow().UtcDateTime : null;
        p.UpdatedAt = time.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync();
        return NoContent();
    }

    private static string? Validate(string? nickname, string? age)
    {
        if (string.IsNullOrWhiteSpace(nickname) || nickname.Trim().Length > 30) return "Use a nickname of 1 to 30 letters.";
        if (age == null || !AgeGroups.All.Contains(age)) return "Pick an age group.";
        return null;
    }

    private async Task<object> ShapeAsync(Child c, Family family, DateOnly today)
    {
        ScreenLimit l = await limits.ForChildAsync(db, c, family);
        List<DailyUsage> usage = await db.DailyUsages.Where(u => u.ChildId == c.Id && u.Date == today).ToListAsync();
        List<LessonProgress> progress = await db.LessonProgresses.Where(p => p.ChildId == c.Id).ToListAsync();
        return new
        {
            id = c.Id,
            nickname = c.Nickname,
            ageGroup = c.AgeGroup,
            loopMinutes = l.LoopMinutes,
            learnMinutes = l.LearnMinutes,
            pendingLoopMinutes = l.PendingLoopMinutes,
            pendingLearnMinutes = l.PendingLearnMinutes,
            changedAt = l.ChangedAt,
            usedLoopSeconds = usage.Sum(u => u.LoopSeconds),
            usedLearnSeconds = usage.Sum(u => u.LearnSeconds),
            progress = progress.Select(p => new { lessonId = p.LessonId, lastStep = p.LastStep, finished = p.FinishedOn != null })
        };
    }
}

using Loop.Web.Data;
using Loop.Web.Entities;
using Loop.Web.Enums;
using Loop.Web.Models;
using Loop.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using P.Pager;

namespace Loop.Web.Controllers;

/// <summary>The "Loop videos" portal page: upload, conversion status, who sees each video.</summary>
[Authorize]
public class ShortsController(ApplicationDbContext context, VideoStorage storage, IVideoStore store) : Controller
{
    public async Task<IActionResult> Index(int page = 1, int pageSize = 10)
    {
        int fid = User.FamilyId();
        return View(await context.Shorts.Where(s => s.FamilyId == fid && s.Purpose == "Loop")
            .OrderByDescending(o => o.CreatedOn)
            .Select(s => new ShortsListDto
            {
                Name = s.Name, Id = s.Id, Size = s.Size, Type = s.Type, URL = "/media/" + s.Id,
                Status = s.Status.ToString(), Reason = s.FailureReason, Seconds = s.Seconds
            }).ToPagerListAsync(page, pageSize));
    }

    public async Task<IActionResult> Details(int? id)
    {
        int fid = User.FamilyId();
        Short? s = await context.Shorts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.FamilyId == fid && x.Purpose == "Loop");
        if (s == null) return NotFound();
        ViewBag.Children = await context.Children.AsNoTracking().Where(c => c.FamilyId == fid).OrderBy(c => c.Id).ToListAsync();
        ViewBag.Selected = await context.LoopVideoChildren.Where(x => x.ShortId == s.Id).Select(x => x.ChildId).ToListAsync();
        return View(s);
    }

    public IActionResult Create() => View();

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, string title, int[]? childIds)
    {
        int fid = User.FamilyId();
        Short? s = await context.Shorts.FirstOrDefaultAsync(x => x.Id == id && x.FamilyId == fid && x.Purpose == "Loop");
        if (s == null) return NotFound();
        if (!string.IsNullOrWhiteSpace(title)) s.Name = title.Trim()[..Math.Min(80, title.Trim().Length)];

        // No children ticked means every child sees it
        int[] valid = await context.Children.Where(c => c.FamilyId == fid && (childIds ?? Array.Empty<int>()).Contains(c.Id)).Select(c => c.Id).ToArrayAsync();
        context.LoopVideoChildren.RemoveRange(context.LoopVideoChildren.Where(x => x.ShortId == id));
        foreach (int c in valid) context.LoopVideoChildren.Add(new LoopVideoChild { ShortId = id, ChildId = c });
        context.Entry(s).State = EntityState.Modified; // phones need to hear about the new audience
        await context.SaveChangesAsync();
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        int fid = User.FamilyId();
        Short? s = await context.Shorts.FirstOrDefaultAsync(x => x.Id == id && x.FamilyId == fid);
        if (s == null) return RedirectToAction(nameof(Index));
        if (await context.LessonSteps.AnyAsync(st => st.ShortId == id))
        {
            TempData["Error"] = "That video is a lesson step. Remove it from the lesson first.";
            return RedirectToAction(nameof(Details), new { id });
        }
        await store.DeleteAsync(s.FileKey);
        if (s.SourceKey != null) storage.Delete(Path.Combine("incoming", Path.GetFileName(s.SourceKey)));
        context.LoopVideoChildren.RemoveRange(context.LoopVideoChildren.Where(x => x.ShortId == id));
        context.Shorts.Remove(s);
        context.DeletedContents.Add(new DeletedContent
        {
            Type = ContentTypeEnum.Short, DeletedContentId = id, FamilyId = fid,
            DeletedOn = DateTime.UtcNow, DeletedBy = User.Identity?.Name
        });
        await context.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }
}

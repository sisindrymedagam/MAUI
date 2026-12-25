using Loop.Web.Data;
using Loop.Web.Entities;
using Loop.Web.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Loop.Web.Controllers;

/// <summary>Video downloads. Signed in only (portal cookie or phone token); supports resuming.</summary>
[Authorize(AuthenticationSchemes = $"{CookieAuthenticationDefaults.AuthenticationScheme},{JwtBearerDefaults.AuthenticationScheme}")]
public class MediaController(ApplicationDbContext context, IVideoStore store) : Controller
{
    [HttpGet("/media/{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        int fid = User.FamilyId();
        // Own family's video, or a step of a starter lesson that every family can see
        Short? video = await context.Shorts.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id && s.Status == VideoStatus.Ready &&
            (s.FamilyId == fid || context.LessonSteps.Any(st => st.ShortId == s.Id &&
                context.Lessons.Any(l => l.Id == st.LessonId && l.FamilyId == null))));
        Stream? stream = video == null ? null : await store.OpenAsync(video.FileKey, HttpContext.RequestAborted);
        if (stream == null)
        {
            return NotFound();
        }
        return File(stream, "video/mp4", enableRangeProcessing: true);
    }
}

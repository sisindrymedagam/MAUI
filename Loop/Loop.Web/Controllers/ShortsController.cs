using Loop.Web.Data;
using Loop.Web.Entities;
using Loop.Web.Models;
using Loop.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using P.Pager;

namespace Loop.Web.Controllers;

[Authorize]
public class ShortsController : Controller
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase) { ".mp4", ".mov" };
    private readonly ApplicationDbContext _context;
    private readonly VideoStorage _storage;

    public ShortsController(ApplicationDbContext context, VideoStorage storage)
    {
        _context = context;
        _storage = storage;
    }

    // GET: Shorts
    public async Task<IActionResult> Index(int page = 1, int pageSize = 10)
    {
        return View(await _context.Shorts.OrderByDescending(o => o.CreatedOn)
            .Select(s => new ShortsListDto
            {
                Name = s.Name,
                Id = s.Id,
                Size = s.Size,
                Type = s.Type,
                URL = "/media/" + s.Id
            }).ToPagerListAsync(page, pageSize));
    }

    // GET: Shorts/Details/5
    public async Task<IActionResult> Details(int? id)
    {
        if (id == null) return NotFound();
        ShortDetailsDto? shortDetails = await _context.Shorts.AsNoTracking().Where(s => s.Id == id).Select(s => new ShortDetailsDto
        {
            Id = s.Id,
            Name = s.Name,
            Size = s.Size,
            Type = s.Type,
            URL = "/media/" + s.Id,
            CreatedBy = s.CreatedBy,
            CreatedOn = s.CreatedOn,
        }).FirstOrDefaultAsync();

        return shortDetails == null ? NotFound() : View(shortDetails);
    }

    // GET: Shorts/Create
    public IActionResult Create()
    {
        return View(new CreateShortDto());
    }

    // POST: Shorts/Create
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
    public async Task<IActionResult> Create(CreateShortDto model)
    {
        const int maxFiles = 3;
        const long maxFileSize = 200L * 1024 * 1024;

        if (model.Files == null || model.Files.Length == 0)
        {
            ModelState.AddModelError("Files", "Please upload at least one video file.");
        }
        else if (model.Files.Length > maxFiles)
        {
            ModelState.AddModelError("Files", $"You can upload a maximum of {maxFiles} files at once.");
        }
        else if (model.Files.Any(f => !AllowedExtensions.Contains(Path.GetExtension(f.FileName))))
        {
            ModelState.AddModelError("Files", "Only MP4 or MOV videos are allowed.");
        }
        else if (model.Files.Any(f => f.Length > maxFileSize))
        {
            ModelState.AddModelError("Files", "Each video must be 200 MB or smaller.");
        }
        else if (!(await Task.WhenAll(model.Files.Select(LooksLikeVideoAsync))).All(ok => ok))
        {
            ModelState.AddModelError("Files", "One of those files isn't a real MP4 or MOV video.");
        }

        if (ModelState.IsValid)
        {
            List<(IFormFile File, string Key)> uploaded = [];
            foreach (IFormFile file in model.Files)
            {
                uploaded.Add((file, await _storage.SaveAsync(file, Path.GetExtension(file.FileName))));
            }

            // Single timestamp taken after all uploads, right before saving, so sync never misses rows
            DateTime now = DateTime.UtcNow;
            foreach ((IFormFile file, string key) in uploaded)
            {
                _context.Add(new Short
                {
                    Name = Path.GetFileNameWithoutExtension(file.FileName),
                    URL = "private",
                    FileKey = key,
                    Size = file.Length,
                    Type = file.ContentType,
                    CreatedOn = now,
                    CreatedBy = User.Identity?.Name
                });
            }
            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index));
        }
        return View(model);
    }

    // POST: Shorts/Delete/5
    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        Short? shorts = await _context.Shorts.FindAsync(id);
        if (shorts != null)
        {
            _storage.Delete(shorts.FileKey);

            _context.Shorts.Remove(shorts);

            await _context.DeletedContents.AddAsync(new DeletedContent
            {
                Type = Enums.ContentTypeEnum.Short,
                DeletedContentId = shorts.Id,
                DeletedOn = DateTime.UtcNow,
                DeletedBy = User.Identity?.Name
            });

            await _context.SaveChangesAsync();
        }
        return RedirectToAction(nameof(Index));
    }

    // MP4 and MOV files carry "ftyp" at byte 4. This checks the real content, not the name.
    private static async Task<bool> LooksLikeVideoAsync(IFormFile file)
    {
        byte[] head = new byte[12];
        await using Stream stream = file.OpenReadStream();
        int read = await stream.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false);
        return read == head.Length && head[4] == 'f' && head[5] == 't' && head[6] == 'y' && head[7] == 'p';
    }

    private const long MaxRequestBytes = 620L * 1024 * 1024;
}

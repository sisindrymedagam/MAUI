using Loop.Web.Data;
using Loop.Web.Entities;
using Loop.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using P.Pager;

namespace Loop.Web.Controllers;

[Authorize]
public class ShortsController : Controller
{
    private readonly string FileUploadPath;
    private readonly string? ConfiguredBaseUrl;
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase) { ".mp4", ".mov", ".webm", ".mkv", ".avi" };
    private readonly ApplicationDbContext _context;
    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _env;

    public ShortsController(ApplicationDbContext context,
        IWebHostEnvironment env, IConfiguration configuration)
    {
        _context = context;
        _env = env;
        _configuration = configuration;
        FileUploadPath = _configuration["FileUpload:FolderPath"] ?? "uploads";
        ConfiguredBaseUrl = _configuration["FileUpload:ServerBaseUrl"];
    }

    private string BaseUrl => (string.IsNullOrWhiteSpace(ConfiguredBaseUrl)
        ? $"{Request.Scheme}://{Request.Host}"
        : ConfiguredBaseUrl).TrimEnd('/');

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
                URL = s.URL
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
            URL = s.URL,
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
    public async Task<IActionResult> Create(CreateShortDto model)
    {
        const int maxFiles = 5;
        const long maxFileSize = 5 * 1024 * 1024; // 5MB

        if (model.Files == null || model.Files.Length == 0)
        {
            ModelState.AddModelError("Files", "Please upload at least one video file.");
        }
        else if (model.Files.Length > maxFiles)
        {
            ModelState.AddModelError("Files", $"You can upload a maximum of {maxFiles} files at once.");
        }
        else if (model.Files.Any(f => !f.ContentType.StartsWith("video/") || !AllowedExtensions.Contains(Path.GetExtension(f.FileName))))
        {
            ModelState.AddModelError("Files", "Only video files are allowed.");
        }
        else if (model.Files.Any(f => f.Length > maxFileSize))
        {
            ModelState.AddModelError("Files", $"Each file must be less than or equal to 5 MB.");
        }

        if (ModelState.IsValid)
        {
            List<(IFormFile File, string Url)> uploaded = [];
            foreach (IFormFile file in model.Files)
            {
                uploaded.Add((file, await UploadFileAsync(file)));
            }

            // Single timestamp taken after all uploads, right before saving, so sync never misses rows
            DateTime now = DateTime.UtcNow;
            foreach ((IFormFile file, string url) in uploaded)
            {
                _context.Add(new Short
                {
                    Name = Path.GetFileNameWithoutExtension(file.FileName),
                    URL = url,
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
            string pathOnly = Uri.TryCreate(shorts.URL, UriKind.Absolute, out Uri? uri) ? uri.AbsolutePath : shorts.URL;
            string uploadsRoot = Path.GetFullPath(Path.Combine(_env.WebRootPath, FileUploadPath)) + Path.DirectorySeparatorChar;
            string fullPath = Path.GetFullPath(Path.Combine(_env.WebRootPath, Uri.UnescapeDataString(pathOnly).TrimStart('/')));

            // Only delete files inside the uploads folder
            if (fullPath.StartsWith(uploadsRoot, StringComparison.OrdinalIgnoreCase) && System.IO.File.Exists(fullPath))
            {
                System.IO.File.Delete(fullPath);
            }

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

    private async Task<string> UploadFileAsync(IFormFile file)
    {
        var uploadPath = Path.Combine(_env.WebRootPath, FileUploadPath);
        if (!Directory.Exists(uploadPath))
            Directory.CreateDirectory(uploadPath);

        var uniqueFileName = Guid.NewGuid() + Path.GetExtension(file.FileName);
        var fullPath = Path.Combine(uploadPath, uniqueFileName);

        using (var stream = new FileStream(fullPath, FileMode.Create))
        {
            await file.CopyToAsync(stream);
        }

        // Return relative path (URL to serve from browser)
        return $"{BaseUrl}/{FileUploadPath}/{uniqueFileName}";
    }

}

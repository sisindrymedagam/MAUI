using Loop.Web.Data;
using Loop.Web.Entities;
using Loop.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Loop.Web.Controllers;

/// <summary>Resumable uploads for the portal: start, send pieces, finish. A weak connection can pick up where it stopped.</summary>
[Authorize]
[Route("uploads")]
public class UploadsController(ApplicationDbContext db, VideoStorage storage, TimeProvider time) : Controller
{
    public const long MaxBytes = 200L * 1024 * 1024;
    public const int ChunkBytes = 4 * 1024 * 1024;
    private static readonly string[] Extensions = [".mp4", ".mov"];

    public record StartV(string FileName, long Size, string Purpose, string Title, int? ReplaceId);

    private string PartPath(Guid id) => Path.Combine(storage.Incoming, id.ToString("N") + ".part");

    [HttpPost("start")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Start([FromBody] StartV model)
    {
        string ext = Path.GetExtension(model.FileName ?? "").ToLowerInvariant();
        if (!Extensions.Contains(ext)) return BadRequest(new { message = "Only MP4 or MOV videos are allowed." });
        if (model.Size <= 0 || model.Size > MaxBytes) return BadRequest(new { message = "Each video must be 200 MB or smaller." });
        if (model.Purpose is not ("Loop" or "Step")) return BadRequest(new { message = "Unknown kind of video." });
        string title = (model.Title ?? "").Trim();
        if (title.Length == 0) title = Path.GetFileNameWithoutExtension(model.FileName!);
        if (title.Length > 80) title = title[..80];

        int fid = User.FamilyId();
        if (model.ReplaceId != null && !await db.Shorts.AnyAsync(s => s.Id == model.ReplaceId && s.FamilyId == fid))
            return NotFound();

        UploadSession session = new()
        {
            Id = Guid.NewGuid(), FamilyId = fid, UserId = User.UserId(), FileName = model.FileName!, Size = model.Size,
            Purpose = model.Purpose, Title = title, ReplaceShortId = model.ReplaceId, CreatedOn = time.GetUtcNow().UtcDateTime
        };
        db.UploadSessions.Add(session);
        await db.SaveChangesAsync();
        return Ok(new { id = session.Id, chunk = ChunkBytes });
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Status(Guid id)
    {
        UploadSession? s = await Mine(id);
        return s == null ? NotFound() : Ok(new { received = s.Received, size = s.Size });
    }

    [HttpPut("{id:guid}")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(ChunkBytes + 1024)]
    public async Task<IActionResult> Chunk(Guid id, [FromQuery] long offset)
    {
        UploadSession? s = await Mine(id);
        if (s == null) return NotFound();
        // Pieces must arrive in order; a repeat of a piece already stored is accepted and ignored
        if (offset != s.Received) return Conflict(new { received = s.Received });

        await using (FileStream file = new(PartPath(id), FileMode.Append, FileAccess.Write))
        {
            await Request.Body.CopyToAsync(file);
        }
        long length = new FileInfo(PartPath(id)).Length;
        if (length > s.Size) { System.IO.File.Delete(PartPath(id)); db.UploadSessions.Remove(s); await db.SaveChangesAsync(); return BadRequest(new { message = "That file is bigger than it said." }); }
        s.Received = length;
        await db.SaveChangesAsync();
        return Ok(new { received = s.Received });
    }

    [HttpPost("{id:guid}/finish")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Finish(Guid id)
    {
        UploadSession? s = await Mine(id);
        if (s == null) return NotFound();
        string part = PartPath(id);
        if (!System.IO.File.Exists(part) || new FileInfo(part).Length != s.Size)
            return BadRequest(new { message = "The upload isn't complete yet." });

        // The real type, not the name: MP4 and MOV carry "ftyp" at byte 4
        byte[] head = new byte[12];
        await using (FileStream f = System.IO.File.OpenRead(part)) { await f.ReadExactlyAsync(head); }
        if (!(head[4] == 'f' && head[5] == 't' && head[6] == 'y' && head[7] == 'p'))
        {
            System.IO.File.Delete(part);
            db.UploadSessions.Remove(s);
            await db.SaveChangesAsync();
            return BadRequest(new { message = "That file isn't a real MP4 or MOV video." });
        }

        string sourceKey = Guid.NewGuid().ToString("N") + ".src";
        System.IO.File.Move(part, Path.Combine(storage.Incoming, sourceKey));

        Short video;
        if (s.ReplaceShortId != null)
        {
            video = await db.Shorts.FirstAsync(x => x.Id == s.ReplaceShortId && x.FamilyId == s.FamilyId);
            string? previous = video.SourceKey;
            video.SourceKey = sourceKey;
            video.Name = s.Title;
            video.Status = VideoStatus.Converting;
            if (previous != null) System.IO.File.Delete(Path.Combine(storage.Incoming, Path.GetFileName(previous)));
        }
        else
        {
            video = new Short
            {
                FamilyId = s.FamilyId, Name = s.Title, Type = "video/mp4", URL = "private", Purpose = s.Purpose,
                Status = VideoStatus.Converting, SourceKey = sourceKey, Size = s.Size,
                CreatedOn = time.GetUtcNow().UtcDateTime, CreatedBy = User.Identity?.Name
            };
            db.Shorts.Add(video);
        }
        db.UploadSessions.Remove(s);
        await db.SaveChangesAsync();
        return Ok(new { id = video.Id });
    }

    private Task<UploadSession?> Mine(Guid id)
    {
        int fid = User.FamilyId();
        return db.UploadSessions.FirstOrDefaultAsync(x => x.Id == id && x.FamilyId == fid);
    }
}

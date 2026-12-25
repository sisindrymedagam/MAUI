using Loop.Web.Data;
using Loop.Web.Entities;
using Loop.Web.Services;
using Loop.Web.Models;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Loop.Web.Controllers.Api;

[Route("api/[controller]")]
[ApiController]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
public class SyncController(ApplicationDbContext context, IConfiguration configuration) : ControllerBase
{
    /// <summary>
    /// Retrieves Shorts updates and deletes since the last synchronization.
    /// </summary>
    /// <param name="lastSync">
    /// The timestamp of the last successful synchronization from the client.  
    /// If null, all records will be returned (initial sync).
    /// </param>
    /// <returns>
    /// A <see cref="SyncViewModel{ShortsListDto}"/> object containing:
    /// <list type="bullet">
    /// <item><description>ServerSyncTime → the server's current UTC time.</description></item>
    /// <item><description>Updates → list of Shorts created/updated since <paramref name="lastSync"/>.</description></item>
    /// <item><description>Deletes → list of Shorts IDs deleted since <paramref name="lastSync"/>.</description></item>
    /// </list>
    /// </returns>
    /// <response code="200">Returns updates and deletes for the client to apply.</response>
    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] DateTime? lastSync)
    {
        DateTime serverTime = DateTime.UtcNow;
        string configured = configuration["FileUpload:ServerBaseUrl"] ?? "";
        string baseUrl = (string.IsNullOrWhiteSpace(configured) ? $"{Request.Scheme}://{Request.Host}" : configured).TrimEnd('/');
        // Small overlap guards against rows committed just after the previous sync time was taken;
        // clients upsert by Id so re-delivery is harmless.
        DateTime? since = lastSync?.ToUniversalTime().AddMinutes(-2);
        SyncDto<ShortsListDto> syncViewModel = new()
        {
            ServerSyncTime = serverTime,
            Updates = await context.Shorts.Where(s => s.FamilyId == User.FamilyId() && s.Purpose == "Loop" && s.Status == VideoStatus.Ready && s.FileKey != null && (since == null || s.CreatedOn > since)).AsNoTracking()
            .Select(s => new ShortsListDto
            {
                Id = s.Id,
                Name = s.Name,
                Type = s.Type,
                Size = s.Size,
                URL = baseUrl + "/media/" + s.Id
            }).ToListAsync(),
            Deletes = await context.DeletedContents.Where(s => s.FamilyId == User.FamilyId() && s.Type == Enums.ContentTypeEnum.Short && (since == null || s.DeletedOn > since))
            .Select(s => s.DeletedContentId).ToListAsync()
        };

        return Ok(syncViewModel);
    }
}

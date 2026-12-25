using Loop.Web.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Loop.Web.Controllers.V1;

[ApiController]
[Route("api/v1/sync")]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
public class SyncV1Controller(SyncBuilder builder, IConfiguration configuration) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] long after = 0)
    {
        string configured = configuration["FileUpload:ServerBaseUrl"] ?? "";
        string baseUrl = (string.IsNullOrWhiteSpace(configured) ? $"{Request.Scheme}://{Request.Host}" : configured).TrimEnd('/');
        return Ok(await builder.BuildAsync(User.FamilyId(), Math.Max(0, after), baseUrl));
    }
}

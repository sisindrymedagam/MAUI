using Loop.Web.Data;
using Loop.Web.Entities;
using Loop.Web.Models;
using Loop.Web.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Loop.Web.Controllers.V1;

[ApiController]
[Route("api/v1/auth")]
public class AuthV1Controller(ApplicationDbContext db, TokenService tokens, LoginThrottle throttle, TimeProvider time) : ControllerBase
{
    private const string Bad = "That email or password isn't right. Try again.";

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login([FromBody] LoginV1 model)
    {
        string email = (model.Email ?? "").Trim().ToLowerInvariant();
        string? address = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (throttle.RetryAfter(email, address) > TimeSpan.Zero)
            return StatusCode(StatusCodes.Status429TooManyRequests, new { message = "Too many tries. Wait a little and try again." });

        User? user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
        if (user == null || string.IsNullOrEmpty(model.Password) || !BCrypt.Net.BCrypt.Verify(model.Password, user.Password))
        {
            throttle.Fail(email, address);
            return Unauthorized(new { message = Bad });
        }
        throttle.Succeed(email, address);

        DateTime now = time.GetUtcNow().UtcDateTime;
        Device device = new()
        {
            UserId = user.Id,
            FamilyId = user.FamilyId,
            Name = string.IsNullOrWhiteSpace(model.DeviceName) ? "Phone" : model.DeviceName.Trim()[..Math.Min(60, model.DeviceName.Trim().Length)],
            CreatedOn = now,
            LastSeen = now
        };
        db.Devices.Add(device);
        string refresh = TokenService.NewRefreshToken();
        device.RefreshTokenHash = TokenService.Hash(refresh);
        await db.SaveChangesAsync();
        return Ok(await BuildAsync(user, device, refresh));
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<IActionResult> Refresh([FromBody] RefreshV1 model)
    {
        if (string.IsNullOrEmpty(model.RefreshToken)) return Unauthorized();
        string hash = TokenService.Hash(model.RefreshToken);
        Device? device = await db.Devices.FirstOrDefaultAsync(d => d.RefreshTokenHash == hash || d.PreviousRefreshTokenHash == hash);
        if (device == null || device.RevokedOn != null) return Unauthorized();

        DateTime now = time.GetUtcNow().UtcDateTime;
        if (device.RefreshTokenHash != hash)
        {
            // An old token came back: someone copied it. End this phone's session.
            device.RevokedOn = now;
            await db.SaveChangesAsync();
            return Unauthorized();
        }
        if (device.LastSeen + TokenService.RefreshLife < now) return Unauthorized();

        User? user = await db.Users.FindAsync(device.UserId);
        if (user == null) return Unauthorized();

        string refresh = TokenService.NewRefreshToken();
        device.PreviousRefreshTokenHash = device.RefreshTokenHash;
        device.RefreshTokenHash = TokenService.Hash(refresh);
        device.LastSeen = now;
        await db.SaveChangesAsync();
        return Ok(await BuildAsync(user, device, refresh));
    }

    [HttpPost("logout")]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
    public async Task<IActionResult> Logout()
    {
        Device? device = await db.Devices.FirstOrDefaultAsync(d => d.Id == User.DeviceId() && d.FamilyId == User.FamilyId());
        if (device != null)
        {
            device.RevokedOn = time.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync();
        }
        return NoContent();
    }

    /// <summary>Lets the phone confirm the parent's password online, to reset a forgotten PIN.</summary>
    [HttpPost("verify-password")]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
    public async Task<IActionResult> VerifyPassword([FromBody] PasswordV1 model)
    {
        string key = $"u{User.UserId()}";
        string? address = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (throttle.RetryAfter(key, address) > TimeSpan.Zero) return StatusCode(StatusCodes.Status429TooManyRequests);
        User? user = await db.Users.FindAsync(User.UserId());
        if (user == null || string.IsNullOrEmpty(model.Password) || !BCrypt.Net.BCrypt.Verify(model.Password, user.Password))
        {
            throttle.Fail(key, address);
            return Unauthorized(new { message = Bad });
        }
        throttle.Succeed(key, address);
        return NoContent();
    }

    private async Task<TokensV1> BuildAsync(User user, Device device, string refresh)
    {
        Family family = await db.Families.FindAsync(user.FamilyId) ?? new Family();
        (string token, DateTime expires) = tokens.CreateAccess(user, device.Id);
        return new TokensV1(token, expires, refresh, device.Id, family.Name, family.TimeZone);
    }
}

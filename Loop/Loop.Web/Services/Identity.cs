using Loop.Web.Data;
using Loop.Web.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace Loop.Web.Services;

public static class ClaimsExtensions
{
    public static int FamilyId(this ClaimsPrincipal p) => int.TryParse(p.FindFirstValue("fid"), out int v) ? v : 0;
    public static int UserId(this ClaimsPrincipal p) => int.TryParse(p.FindFirstValue(ClaimTypes.NameIdentifier), out int v) ? v : 0;
    public static int DeviceId(this ClaimsPrincipal p) => int.TryParse(p.FindFirstValue("did"), out int v) ? v : 0;
}

public class TokenService(IConfiguration configuration, TimeProvider time)
{
    public static readonly TimeSpan AccessLife = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan RefreshLife = TimeSpan.FromDays(90);

    public static List<Claim> UserClaims(User user) =>
    [
        new(ClaimTypes.NameIdentifier, user.Id.ToString()),
        new(ClaimTypes.Name, user.Name),
        new(ClaimTypes.Email, user.Email),
        new(ClaimTypes.Role, user.Role),
        new("fid", user.FamilyId.ToString()),
        new("stamp", user.SecurityStamp)
    ];

    public (string Token, DateTime Expires) CreateAccess(User user, int? deviceId)
    {
        List<Claim> claims = UserClaims(user);
        if (deviceId != null) claims.Add(new Claim("did", deviceId.Value.ToString()));
        DateTime expires = time.GetUtcNow().UtcDateTime + AccessLife;
        JwtSecurityToken token = new(
            configuration["Jwt:Issuer"], configuration["Jwt:Audience"], claims, expires: expires,
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["Jwt:Key"]!)), SecurityAlgorithms.HmacSha256));
        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }

    public static string NewRefreshToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

    public static string Hash(string refreshToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken)));
}

public static class PasswordChange
{
    /// <summary>New password, new security stamp, every phone signed out.</summary>
    public static async Task ApplyAsync(ApplicationDbContext db, User user, string newPassword)
    {
        user.Password = BCrypt.Net.BCrypt.HashPassword(newPassword);
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        user.UpdatedOn = DateTime.UtcNow;
        foreach (Device d in await db.Devices.Where(d => d.UserId == user.Id && d.RevokedOn == null).ToListAsync())
            d.RevokedOn = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }
}

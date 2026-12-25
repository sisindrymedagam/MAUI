using Loop.Web.Data;
using Loop.Web.Entities;
using Loop.Web.Models;
using Loop.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace Loop.Web.Controllers;

public class AccountController(ApplicationDbContext context, IConfiguration configuration, LoginThrottle throttle) : Controller
{
    private const string BadLogin = "That email or password isn't right. Try again.";

    public IActionResult Index() => RedirectToActionPermanent("Login");

    [HttpGet]
    public async Task<IActionResult> Login()
    {
        if (!await context.Users.AnyAsync()) return RedirectToAction(nameof(Setup));
        ViewData["Title"] = "Login";
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginDto model)
    {
        ViewData["Title"] = "Login";
        if (!ModelState.IsValid) return View();

        string email = model.Email.Trim().ToLowerInvariant();
        string? address = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (throttle.RetryAfter(email, address) > TimeSpan.Zero)
        {
            ModelState.AddModelError("", "Too many tries. Wait a little and try again.");
            return View();
        }

        User? user = await FindUserAsync(email);
        if (user == null || !BCrypt.Net.BCrypt.Verify(model.Password, user.Password))
        {
            throttle.Fail(email, address);
            ModelState.AddModelError("", BadLogin);
            return View();
        }
        throttle.Succeed(email, address);

        ClaimsIdentity identity = new(Claims(user), CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = true });
        return RedirectToAction("Index", "Shorts");
    }

    /// <summary>Legacy phone sign-in. Kept until every phone uses /api/v1/auth.</summary>
    [HttpPost]
    [AllowAnonymous]
    public async Task<IActionResult> Token([FromBody] LoginDto model)
    {
        if (!ModelState.IsValid) return Unauthorized(BadLogin);

        string email = model.Email.Trim().ToLowerInvariant();
        string? address = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (throttle.RetryAfter(email, address) > TimeSpan.Zero)
        {
            return StatusCode(StatusCodes.Status429TooManyRequests, "Too many tries. Wait a little and try again.");
        }

        User? user = await FindUserAsync(email);
        if (user == null || !BCrypt.Net.BCrypt.Verify(model.Password, user.Password))
        {
            throttle.Fail(email, address);
            return Unauthorized(BadLogin);
        }
        throttle.Succeed(email, address);

        SymmetricSecurityKey key = new(Encoding.UTF8.GetBytes(configuration["Jwt:Key"]!));
        JwtSecurityToken token = new(
            issuer: configuration["Jwt:Issuer"],
            audience: configuration["Jwt:Audience"],
            claims: Claims(user),
            expires: DateTime.UtcNow.AddDays(30),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return Ok(new
        {
            token = new JwtSecurityTokenHandler().WriteToken(token),
            expiration = token.ValidTo
        });
    }

    // The first screen on a new server. It works once: when there are no accounts it creates the Owner.
    [HttpGet]
    public async Task<IActionResult> Setup()
    {
        if (await context.Users.AnyAsync()) return NotFound();
        ViewData["Title"] = "Set up";
        return View(new RegisterDto());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Setup(RegisterDto model)
    {
        if (await context.Users.AnyAsync()) return NotFound();
        ViewData["Title"] = "Set up";
        if (model.Password.Length < 10)
        {
            ModelState.AddModelError(nameof(model.Password), "Use at least 10 characters.");
        }
        if (!ModelState.IsValid) return View(model);

        Family? family = await context.Families.OrderBy(f => f.Id).FirstOrDefaultAsync();
        if (family == null)
        {
            family = new Family();
            context.Families.Add(family);
            await context.SaveChangesAsync();
        }
        context.Users.Add(new User
        {
            FamilyId = family.Id,
            Name = model.Name.Trim(),
            Email = model.Email.Trim().ToLowerInvariant(),
            Password = BCrypt.Net.BCrypt.HashPassword(model.Password),
            Role = Roles.Owner,
            CreatedOn = DateTime.UtcNow,
            CreatedBy = "Setup"
        });
        try
        {
            await context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return NotFound();
        }
        // The server now has a family, so the starter lessons can be installed
        await HttpContext.RequestServices.GetRequiredService<StarterPack>().InstallAsync();
        return RedirectToAction(nameof(Login));
    }

    [HttpGet]
    [Authorize]
    public IActionResult ChangePassword() => View(new ChangePasswordV());

    /// <summary>Changing the password ends every session: the portal and every phone.</summary>
    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(ChangePasswordV model)
    {
        User? user = await context.Users.FindAsync(User.UserId());
        if (user == null) return NotFound();
        if (!BCrypt.Net.BCrypt.Verify(model.Current ?? "", user.Password))
            ModelState.AddModelError(nameof(model.Current), "That isn't your current password.");
        if ((model.New ?? "").Length < 10)
            ModelState.AddModelError(nameof(model.New), "Use at least 10 characters.");
        if (!ModelState.IsValid) return View(model);

        await PasswordChange.ApplyAsync(context, user, model.New!);
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction(nameof(Login));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Login");
    }

    private Task<User?> FindUserAsync(string email) =>
        context.Users.FirstOrDefaultAsync(u => u.Email == email);

    private static List<Claim> Claims(User user) => TokenService.UserClaims(user);
}

public class ChangePasswordV
{
    [System.ComponentModel.DataAnnotations.DataType(System.ComponentModel.DataAnnotations.DataType.Password)]
    public string? Current { get; set; }
    [System.ComponentModel.DataAnnotations.DataType(System.ComponentModel.DataAnnotations.DataType.Password)]
    public string? New { get; set; }
}

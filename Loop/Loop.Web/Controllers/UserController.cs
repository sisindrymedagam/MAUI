using Loop.Web.Data;
using Loop.Web.Entities;
using Loop.Web.Models;
using Loop.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using P.Pager;

namespace Loop.Web.Controllers;

[Authorize(Roles = Roles.Owner)]
public class UserController(ApplicationDbContext context) : Controller
{
    public async Task<IActionResult> Index(int page = 1, int pageSize = 10)
    {
        int fid = User.FamilyId();
        return View(await context.Users
            .Where(u => u.FamilyId == fid)
            .OrderByDescending(o => o.CreatedOn)
            .Select(s => new UserListDto { Id = s.Id, Email = s.Email, Name = s.Name })
            .ToPagerListAsync(page, pageSize));
    }

    public IActionResult Create() => View();

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(RegisterDto register)
    {
        if (!ModelState.IsValid) return View(register);

        string email = register.Email.Trim().ToLowerInvariant();
        if (await context.Users.AnyAsync(u => u.Email == email))
        {
            ModelState.AddModelError("Email", "Email is already registered.");
            return View(register);
        }

        context.Users.Add(new User
        {
            FamilyId = User.FamilyId(),
            Name = register.Name.Trim(),
            Email = email,
            Password = BCrypt.Net.BCrypt.HashPassword(register.Password),
            Role = Roles.Parent,
            CreatedOn = DateTime.UtcNow,
            CreatedBy = User.Identity?.Name
        });
        await context.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> ResetPassword(int id)
    {
        User? user = await context.Users.FirstOrDefaultAsync(u => u.Id == id && u.FamilyId == User.FamilyId());
        if (user == null) return NotFound();
        return View(new ChangePasswordDto { Id = id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(ChangePasswordDto model)
    {
        User? user = await context.Users.FirstOrDefaultAsync(u => u.Id == model.Id && u.FamilyId == User.FamilyId());
        if (user == null) return NotFound();
        if (model.NewPassword.Length < 10) ModelState.AddModelError(nameof(model.NewPassword), "Use at least 10 characters.");
        if (!ModelState.IsValid) return View(model);
        await PasswordChange.ApplyAsync(context, user, model.NewPassword);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        int fid = User.FamilyId();
        if (User.UserId() == id) return BadRequest("You cannot delete your own account.");

        User? user = await context.Users.FirstOrDefaultAsync(u => u.Id == id && u.FamilyId == fid);
        if (user != null)
        {
            context.Devices.RemoveRange(context.Devices.Where(d => d.UserId == id));
            context.Users.Remove(user);
            await context.SaveChangesAsync();
        }
        return RedirectToAction(nameof(Index));
    }
}

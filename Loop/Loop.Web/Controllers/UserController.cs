using Loop.Web.Data;
using Loop.Web.Entities;
using Loop.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using P.Pager;

namespace Loop.Web.Controllers;

[Authorize(Roles = Roles.Owner)]
public class UserController(ApplicationDbContext context) : Controller
{
    public async Task<IActionResult> Index(int page = 1, int pageSize = 10)
    {
        var users = await context.Users
            .OrderByDescending(o => o.CreatedOn)
            .Select(s => new UserListDto
            {
                Id = s.Id,
                Email = s.Email,
                Name = s.Name
            }).ToPagerListAsync(page, pageSize);
        return View(users);
    }

    public IActionResult Create()
    {
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(RegisterDto register)
    {
        if (!ModelState.IsValid)
        {
            return View(register);
        }

        register.Email = register.Email.ToLower();

        var user = context.Users.FirstOrDefault(u => u.Email == register.Email);

        if (user != null)
        {
            ModelState.AddModelError("Email", "Email is already registered.");
            return View(register);
        }

        user = new Entities.User
        {
            Name = register.Name,
            Email = register.Email,
            Password = BCrypt.Net.BCrypt.HashPassword(register.Password),
            Role = Roles.Parent,
            CreatedOn = DateTime.UtcNow,
            CreatedBy = User.Identity?.Name
        };

        context.Users.Add(user);
        await context.SaveChangesAsync();

        return RedirectToAction(nameof(Index));
    }


    // POST: User/Delete/5
    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) == id.ToString() || await context.Users.CountAsync() <= 1)
        {
            return BadRequest("You cannot delete your own account or the last remaining user.");
        }

        User? user = await context.Users.FindAsync(id);
        if (user != null)
        {
            context.Users.Remove(user);

            await context.SaveChangesAsync();
        }
        return RedirectToAction(nameof(Index));
    }

}

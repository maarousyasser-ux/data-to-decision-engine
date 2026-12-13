using DataToDecision.Web.Data;
using DataToDecision.Web.Extensions;
using DataToDecision.Web.Models.Entities;
using DataToDecision.Web.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DataToDecision.Web.Controllers;

[Authorize(Policy = ServiceCollectionExtensions.AdminPolicy)]
public class AdminController : Controller
{
    private readonly AppDbContext _db;
    private readonly UserManager<AppUser> _users;
    private readonly ILogger<AdminController> _logger;

    public AdminController(AppDbContext db, UserManager<AppUser> users, ILogger<AdminController> logger)
    {
        _db = db;
        _users = users;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Users(CancellationToken ct)
    {
        var roles = await (from ur in _db.UserRoles
                           join r in _db.Roles on ur.RoleId equals r.Id
                           select new { ur.UserId, r.Name }).ToListAsync(ct);
        var roleByUser = roles.GroupBy(r => r.UserId).ToDictionary(g => g.Key, g => g.First().Name!);
        var now = DateTimeOffset.UtcNow;

        var users = await _db.Users.AsNoTracking()
            .Select(u => new { u.Id, u.FullName, u.Email, u.CreatedAt, u.LockoutEnd, Datasets = u.Datasets.Count })
            .ToListAsync(ct);

        return View(new AdminUsersViewModel
        {
            CurrentUserId = User.GetUserId(),
            Users = users.Select(u => new AdminUserRowViewModel
            {
                Id = u.Id,
                FullName = u.FullName,
                Email = u.Email ?? "",
                Role = roleByUser.GetValueOrDefault(u.Id, AppRoles.Analyste),
                CreatedAt = u.CreatedAt,
                DatasetCount = u.Datasets,
                IsActive = u.LockoutEnd is null || u.LockoutEnd <= now,
            }).ToList(),
        });
    }

    [HttpPost]
    public async Task<IActionResult> SetRole(string userId, string role)
    {
        if (!AppRoles.All.Contains(role)) return BadRequest();
        if (userId == User.GetUserId())
        {
            TempData["Error"] = "You cannot change your own role.";
            return RedirectToAction(nameof(Users));
        }
        var user = await _users.FindByIdAsync(userId);
        if (user is null) return NotFound();

        var current = await _users.GetRolesAsync(user);
        await _users.RemoveFromRolesAsync(user, current);
        await _users.AddToRoleAsync(user, role);
        // The role is in the auth cookie: force a new sign-in so it is applied immediately.
        await _users.UpdateSecurityStampAsync(user);

        _logger.LogInformation("Role of {Email} set to {Role} by {Admin}", user.Email, role, User.Identity?.Name);
        TempData["Success"] = $"{user.FullName} is now {AppRoles.Label(role)}.";
        return RedirectToAction(nameof(Users));
    }

    [HttpPost]
    public async Task<IActionResult> SetActive(string userId, bool active)
    {
        if (userId == User.GetUserId())
        {
            TempData["Error"] = "You cannot disable your own account.";
            return RedirectToAction(nameof(Users));
        }
        var user = await _users.FindByIdAsync(userId);
        if (user is null) return NotFound();

        await _users.SetLockoutEnabledAsync(user, true);
        await _users.SetLockoutEndDateAsync(user, active ? null : DateTimeOffset.MaxValue);
        await _users.UpdateSecurityStampAsync(user);

        TempData["Success"] = $"The account of {user.FullName} is {(active ? "enabled" : "disabled")}.";
        return RedirectToAction(nameof(Users));
    }

    [HttpGet]
    public async Task<IActionResult> Rules(CancellationToken ct)
    {
        var rules = await _db.RuleSettings.AsNoTracking().OrderBy(r => r.Id).ToListAsync(ct);
        return View(new AdminRulesViewModel
        {
            Rules = rules.Select(r => new RuleSettingRowViewModel
            {
                Id = r.Id,
                RuleKey = r.RuleKey,
                Label = r.Label,
                Description = r.Description,
                Threshold = r.Threshold,
                Unit = r.Unit,
                Severity = r.Severity,
                IsEnabled = r.IsEnabled,
            }).ToList(),
        });
    }

    [HttpPost]
    public async Task<IActionResult> Rules(AdminRulesViewModel model, CancellationToken ct)
    {
        var rules = await _db.RuleSettings.ToListAsync(ct);
        foreach (var input in model.Rules)
        {
            var rule = rules.FirstOrDefault(r => r.Id == input.Id && r.RuleKey == input.RuleKey);
            if (rule is null) continue;
            if (input.Threshold < 0 || input.Threshold > 1_000_000)
            {
                TempData["Error"] = $"Invalid threshold for “{rule.Label}”.";
                return RedirectToAction(nameof(Rules));
            }
            rule.Threshold = input.Threshold;
            rule.IsEnabled = input.IsEnabled;
        }
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = "Rules saved. They apply to the next dashboard build.";
        return RedirectToAction(nameof(Rules));
    }
}

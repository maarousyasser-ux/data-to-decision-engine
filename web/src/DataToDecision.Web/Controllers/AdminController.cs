using DataToDecision.Web.Services.Audit;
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
    private readonly UserManager<ApplicationUser> _users;
    private readonly ILogger<AdminController> _logger;
    private readonly IAuditService _audit;

    public AdminController(AppDbContext db, UserManager<ApplicationUser> users, ILogger<AdminController> logger, IAuditService audit)
    {
        _db = db;
        _users = users;
        _logger = logger;
        _audit = audit;
    }

    [HttpGet]
    public async Task<IActionResult> Users(string? search, string? role, string? status, CancellationToken ct)
    {
        var roles = await (from ur in _db.UserRoles
                           join r in _db.Roles on ur.RoleId equals r.Id
                           select new { ur.UserId, r.Name }).ToListAsync(ct);
        var roleByUser = roles.GroupBy(r => r.UserId).ToDictionary(g => g.Key, g => g.First().Name!);

        var users = await _db.Users.AsNoTracking()
            .OrderByDescending(u => u.CreatedAt)
            .Select(u => new AdminUserRowViewModel
            {
                Id = u.Id,
                FullName = u.FirstName + " " + u.LastName,
                Email = u.Email ?? "",
                CreatedAt = u.CreatedAt,
                LastLoginAt = u.LastLoginAt,
                EmailConfirmed = u.EmailConfirmed,
                DatasetCount = u.Datasets.Count,
                IsActive = u.IsActive,
            })
            .ToListAsync(ct);
        users.ForEach(u => u.Role = roleByUser.GetValueOrDefault(u.Id, AppRoles.Analyste));

        IEnumerable<AdminUserRowViewModel> filtered = users;
        if (!string.IsNullOrWhiteSpace(search))
        {
            filtered = filtered.Where(u => u.FullName.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase)
                                           || u.Email.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        if (AppRoles.All.Contains(role)) filtered = filtered.Where(u => u.Role == role);
        if (status is "active" or "disabled") filtered = filtered.Where(u => u.IsActive == (status == "active"));

        return View(new AdminUsersViewModel
        {
            CurrentUserId = User.GetUserId(),
            Users = filtered.ToList(),
            Search = search,
            RoleFilter = role,
            StatusFilter = status,
        });
    }

    [HttpGet]
    public async Task<IActionResult> Jobs(CancellationToken ct) => View(await _db.ProcessingJobs.AsNoTracking()
        .OrderByDescending(j => j.CreatedAt)
        .Take(100)
        .Select(j => new AdminJobRow(j.Id, j.DatasetId, j.Dataset!.Name, j.Dataset.User!.Email ?? "", j.JobType, j.Status,
            j.CreatedAt, j.StartedAt, j.FinishedAt, j.ErrorMessage, j.CorrelationId))
        .ToListAsync(ct));

    [HttpGet]
    public async Task<IActionResult> Audit(CancellationToken ct) =>
        View(await _db.AuditLogs.AsNoTracking().OrderByDescending(a => a.Timestamp).Take(200).ToListAsync(ct));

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

        user.IsActive = active;
        if (active) user.LockoutEnd = null;
        await _users.UpdateAsync(user);
        await _users.UpdateSecurityStampAsync(user);
        await _audit.LogAsync(active ? "AccountEnabled" : "AccountDisabled", "User", user.Id);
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
        var changed = new List<string>();
        foreach (var input in model.Rules)
        {
            var rule = rules.FirstOrDefault(r => r.Id == input.Id && r.RuleKey == input.RuleKey);
            if (rule is null) continue;
            if (input.Threshold < 0 || input.Threshold > 1_000_000)
            {
                TempData["Error"] = $"Invalid threshold for “{rule.Label}”.";
                return RedirectToAction(nameof(Rules));
            }
            if (rule.Threshold == input.Threshold && rule.IsEnabled == input.IsEnabled) continue;
            rule.Threshold = input.Threshold;
            rule.IsEnabled = input.IsEnabled;
            rule.UpdatedBy = User.Identity?.Name;
            rule.UpdatedAt = DateTime.UtcNow;
            changed.Add(rule.RuleKey);
        }
        await _db.SaveChangesAsync(ct);
        if (changed.Count > 0) await _audit.LogAsync("RulesChanged", "RuleSetting", null, new { changed }, ct: ct);
        TempData["Success"] = "Rules saved. They apply to the next dashboard build.";
        return RedirectToAction(nameof(Rules));
    }
}

using System.ComponentModel.DataAnnotations;
using DataToDecision.Web.Models.Entities;
using DataToDecision.Web.Models.ViewModels;
using DataToDecision.Web.Services.Audit;
using DataToDecision.Web.Services.Email;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace DataToDecision.Web.Controllers;

public class ProfileController : Controller
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly IAppEmailSender _email;
    private readonly IAuditService _audit;

    public ProfileController(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn, IAppEmailSender email, IAuditService audit)
    {
        _users = users;
        _signIn = signIn;
        _email = email;
        _audit = audit;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var user = await _users.GetUserAsync(User);
        if (user is null) return Challenge();
        var roles = await _users.GetRolesAsync(user);
        return View(new ProfileViewModel
        {
            FirstName = user.FirstName, LastName = user.LastName, Email = user.Email ?? "",
            Role = AppRoles.Label(roles.FirstOrDefault() ?? AppRoles.Analyste),
        });
    }

    [HttpPost]
    public async Task<IActionResult> Update(ProfileViewModel model)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null) return Challenge();
        if (string.IsNullOrWhiteSpace(model.FirstName) || string.IsNullOrWhiteSpace(model.LastName)
            || model.FirstName.Length > 50 || model.LastName.Length > 50)
        {
            TempData["Error"] = "Enter a first and a last name (50 characters at most).";
            return RedirectToAction(nameof(Index));
        }

        user.FirstName = model.FirstName.Trim();
        user.LastName = model.LastName.Trim();
        await _users.UpdateAsync(user);
        TempData["Success"] = "Your profile has been updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> ChangeEmail(string? newEmail, string? password)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null) return Challenge();

        if (string.IsNullOrWhiteSpace(newEmail) || !new EmailAddressAttribute().IsValid(newEmail)
            || !await _users.CheckPasswordAsync(user, password ?? ""))
        {
            TempData["Error"] = "Enter a valid new address and your current password.";
            return RedirectToAction(nameof(Index));
        }

        // The address only changes once the new one is verified (RF-10A). Same message if it is already taken.
        if (await _users.FindByEmailAsync(newEmail) is null)
        {
            var token = AccountController.Encode(await _users.GenerateChangeEmailTokenAsync(user, newEmail));
            var link = Url.Action(nameof(ConfirmEmailChange), "Profile", new { email = newEmail, token }, Request.Scheme)!;
            await _email.SendLinkAsync(newEmail, "Confirm your new email address", "Confirm the change of your sign-in address:", link);
        }

        TempData["Success"] = $"A confirmation link has been sent to {newEmail}. Your current address stays active until then.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> ConfirmEmailChange(string? email, string? token)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null) return Challenge();

        var result = email is null || token is null
            ? IdentityResult.Failed()
            : await _users.ChangeEmailAsync(user, email, AccountController.Decode(token));
        if (result.Succeeded)
        {
            await _users.SetUserNameAsync(user, email);
            await _signIn.RefreshSignInAsync(user);
            await _audit.LogAsync("EmailChanged", "User", user.Id);
            TempData["Success"] = "Your email address has been changed.";
        }
        else
        {
            TempData["Error"] = "This confirmation link is not valid or has expired.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null) return Challenge();

        if (!ModelState.IsValid)
        {
            TempData["Error"] = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Index));
        }

        var result = await _users.ChangePasswordAsync(user, model.CurrentPassword, model.Password);
        if (result.Succeeded)
        {
            await _signIn.RefreshSignInAsync(user);
            await _audit.LogAsync("PasswordChanged", "User", user.Id);
            TempData["Success"] = "Your password has been changed.";
        }
        else
        {
            TempData["Error"] = string.Join(" ", result.Errors.Select(e => e.Description));
        }

        return RedirectToAction(nameof(Index));
    }
}

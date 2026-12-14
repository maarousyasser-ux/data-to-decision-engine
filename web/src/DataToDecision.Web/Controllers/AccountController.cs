using System.Text;
using DataToDecision.Web.Extensions;
using DataToDecision.Web.Models.Entities;
using DataToDecision.Web.Models.ViewModels;
using DataToDecision.Web.Services.Audit;
using DataToDecision.Web.Services.Email;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;

namespace DataToDecision.Web.Controllers;

[EnableRateLimiting(ServiceCollectionExtensions.AuthRateLimit)]
public class AccountController : Controller
{
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IAppEmailSender _email;
    private readonly IAuditService _audit;
    private readonly IWebHostEnvironment _env;

    public AccountController(SignInManager<ApplicationUser> signIn, UserManager<ApplicationUser> users,
        IAppEmailSender email, IAuditService audit, IWebHostEnvironment env)
    {
        _signIn = signIn;
        _users = users;
        _email = email;
        _audit = audit;
        _env = env;
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true) return RedirectToLocal(returnUrl);
        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [AllowAnonymous]
    [HttpPost]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var user = await _users.FindByEmailAsync(model.Email);
        var result = user is null
            ? Microsoft.AspNetCore.Identity.SignInResult.Failed
            : await _signIn.PasswordSignInAsync(user, model.Password, model.RememberMe, lockoutOnFailure: true);
        if (result.Succeeded)
        {
            user!.LastLoginAt = DateTime.UtcNow;
            await _users.UpdateAsync(user);
            return RedirectToLocal(model.ReturnUrl);
        }

        if (user is not null)
        {
            await _audit.LogAsync(result.IsLockedOut ? "LoginLockedOut" : "LoginFailed", "User", user.Id, actor: user);

            // Only someone who knows the password learns that the address is not verified yet.
            if (result.IsNotAllowed && !user.EmailConfirmed && await _users.CheckPasswordAsync(user, model.Password))
            {
                return View("VerifyEmail", new VerifyEmailViewModel { Email = user.Email });
            }
        }

        // Same message whether the account exists or not.
        ModelState.AddModelError(string.Empty, result.IsLockedOut
            ? "Too many attempts. Try again in a few minutes or reset your password."
            : "Invalid email or password.");
        return View(model);
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Register(string? returnUrl = null) => View(new RegisterViewModel { ReturnUrl = returnUrl });

    [AllowAnonymous]
    [HttpPost]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        // The role is never read from the request: a visitor always becomes an Analyste (RF-12A).
        var user = new ApplicationUser
        {
            UserName = model.Email, Email = model.Email,
            FirstName = model.FirstName.Trim(), LastName = model.LastName.Trim(),
        };
        var result = await _users.CreateAsync(user, model.Password);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Code is "DuplicateUserName" or "DuplicateEmail"
                    ? "An account already exists with this email address."
                    : error.Description);
            }

            return View(model);
        }

        await _users.AddToRoleAsync(user, AppRoles.Analyste);
        await _audit.LogAsync("Register", "User", user.Id, actor: user);
        var link = await SendConfirmationAsync(user);
        return View("VerifyEmail", new VerifyEmailViewModel { Email = user.Email, DevelopmentLink = _env.IsDevelopment() ? link : null });
    }

    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> VerifyEmail(string? userId, string? token)
    {
        if (userId is null || token is null) return View(new VerifyEmailViewModel());

        var user = await _users.FindByIdAsync(userId);
        if (user is null) return View(new VerifyEmailViewModel { State = "invalid" });
        if (user.EmailConfirmed) return View(new VerifyEmailViewModel { State = "already" });

        var result = await _users.ConfirmEmailAsync(user, Decode(token));
        return View(new VerifyEmailViewModel { State = result.Succeeded ? "confirmed" : "invalid", Email = user.Email });
    }

    [AllowAnonymous]
    [HttpPost]
    public async Task<IActionResult> ResendConfirmation(string? email)
    {
        var user = string.IsNullOrWhiteSpace(email) ? null : await _users.FindByEmailAsync(email);
        if (user is { EmailConfirmed: false }) await SendConfirmationAsync(user);
        TempData["Success"] = "If an account is waiting for verification, a new link has been sent.";
        return RedirectToAction(nameof(Login));
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult ForgotPassword() => View(new ForgotPasswordViewModel());

    [AllowAnonymous]
    [HttpPost]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var user = await _users.FindByEmailAsync(model.Email);
        if (user is { EmailConfirmed: true, IsActive: true })
        {
            var token = Encode(await _users.GeneratePasswordResetTokenAsync(user));
            var link = Url.Action(nameof(ResetPassword), "Account", new { userId = user.Id, token }, Request.Scheme)!;
            await _email.SendLinkAsync(user.Email!, "Reset your password", "Choose a new password with this link:", link);
        }

        // Neutral answer whether the account exists or not (RF-06A).
        TempData["Success"] = "If an account exists for this address, a reset link has been sent.";
        return RedirectToAction(nameof(Login));
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult ResetPassword(string? userId, string? token)
    {
        if (userId is null || token is null) return RedirectToAction(nameof(ForgotPassword));
        return View(new ResetPasswordViewModel { UserId = userId, Token = token });
    }

    [AllowAnonymous]
    [HttpPost]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var user = await _users.FindByIdAsync(model.UserId);
        var result = user is null
            ? IdentityResult.Failed(new IdentityError { Code = "InvalidToken" })
            : await _users.ResetPasswordAsync(user, Decode(model.Token), model.Password);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Code == "InvalidToken"
                    ? "This link is no longer valid. Ask for a new one."
                    : error.Description);
            }

            return View(model);
        }

        // The new security stamp makes the link unusable a second time.
        await _users.SetLockoutEndDateAsync(user!, null);
        await _audit.LogAsync("PasswordReset", "User", user!.Id, actor: user);
        TempData["Success"] = "Your password has been changed. Sign in with the new one.";
        return RedirectToAction(nameof(Login));
    }

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await _signIn.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult AccessDenied() => View();

    private async Task<string> SendConfirmationAsync(ApplicationUser user)
    {
        var token = Encode(await _users.GenerateEmailConfirmationTokenAsync(user));
        var link = Url.Action(nameof(VerifyEmail), "Account", new { userId = user.Id, token }, Request.Scheme)!;
        await _email.SendLinkAsync(user.Email!, "Verify your email address", "Activate your DataToDecision account with this link:", link);
        return link;
    }

    internal static string Encode(string token) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

    internal static string Decode(string token)
    {
        try
        {
            return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token));
        }
        catch (FormatException)
        {
            return string.Empty;
        }
    }

    private IActionResult RedirectToLocal(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? LocalRedirect(returnUrl)
            : RedirectToAction("Index", "Datasets");
}

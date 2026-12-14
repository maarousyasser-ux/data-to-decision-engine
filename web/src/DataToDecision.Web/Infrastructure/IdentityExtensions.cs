using DataToDecision.Web.Models.Entities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace DataToDecision.Web.Infrastructure;

/// <summary>A deactivated account cannot sign in.</summary>
public class ActiveSignInManager : SignInManager<ApplicationUser>
{
    public ActiveSignInManager(UserManager<ApplicationUser> userManager, IHttpContextAccessor contextAccessor,
        IUserClaimsPrincipalFactory<ApplicationUser> claimsFactory, IOptions<IdentityOptions> options,
        ILogger<SignInManager<ApplicationUser>> logger, IAuthenticationSchemeProvider schemes, IUserConfirmation<ApplicationUser> confirmation)
        : base(userManager, contextAccessor, claimsFactory, options, logger, schemes, confirmation)
    {
    }

    public override async Task<bool> CanSignInAsync(ApplicationUser user) => user.IsActive && await base.CanSignInAsync(user);
}

/// <summary>Refuses the passwords everybody tries first, and passwords containing the account name.</summary>
public class CommonPasswordValidator : IPasswordValidator<ApplicationUser>
{
    private static readonly string[] Weak = { "password", "motdepasse", "azerty", "qwerty", "123456", "admin", "welcome", "bienvenue" };

    public Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user, string? password)
    {
        var lower = (password ?? "").ToLowerInvariant();
        var local = (user.Email ?? "").Split('@')[0].ToLowerInvariant();

        // A weak word is refused when it is most of the password, not when a long passphrase contains it.
        var weak = Weak.Any(w => lower.Contains(w) && lower.Length < w.Length + 6) || local.Length >= 4 && lower.Contains(local);

        return Task.FromResult(weak
            ? IdentityResult.Failed(new IdentityError { Code = "CommonPassword", Description = "This password is too easy to guess. Use a longer phrase." })
            : IdentityResult.Success);
    }
}

using System.Security.Claims;
using DataToDecision.Web.Models.ViewModels;

namespace DataToDecision.Web.Extensions;

public static class ClaimsPrincipalExtensions
{
    public static string GetUserId(this ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("User is not authenticated.");

    public static bool IsAdmin(this ClaimsPrincipal user) => user.IsInRole(AppRoles.Admin);

    /// <summary>Admin and Analyste can modify data; the Décideur is read-only.</summary>
    public static bool CanEdit(this ClaimsPrincipal user) => user.IsInRole(AppRoles.Admin) || user.IsInRole(AppRoles.Analyste);
}

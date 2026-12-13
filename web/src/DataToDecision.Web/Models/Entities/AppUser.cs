using Microsoft.AspNetCore.Identity;

namespace DataToDecision.Web.Models.Entities;

/// <summary>Application user (ASP.NET Identity). The role is stored in the Identity role tables.</summary>
public class AppUser : IdentityUser
{
    public string FullName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<Dataset> Datasets { get; set; } = new List<Dataset>();
}

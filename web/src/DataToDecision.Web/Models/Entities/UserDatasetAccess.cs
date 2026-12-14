namespace DataToDecision.Web.Models.Entities;

public static class AccessPermissions
{
    public const string View = "View";
    public const string Export = "Export";
}

/// <summary>Explicit share of a dataset with a Décideur.</summary>
public class UserDatasetAccess
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }
    public int DatasetId { get; set; }
    public Dataset? Dataset { get; set; }
    public string Permission { get; set; } = AccessPermissions.View;
    public string? GrantedBy { get; set; }
    public DateTime GrantedAt { get; set; } = DateTime.UtcNow;
}

namespace DataToDecision.Web.Models.ViewModels;

/// <summary>Identity role names (no accent in the key, accent only in the label).</summary>
public static class AppRoles
{
    public const string Admin = "Admin";
    public const string Analyste = "Analyste";
    public const string Decideur = "Decideur";

    public static readonly string[] All = { Admin, Analyste, Decideur };

    public static string Label(string role) => role == Decideur ? "Décideur" : role;
}

public class AdminUsersViewModel
{
    public List<AdminUserRowViewModel> Users { get; set; } = new();
    public string[] Roles { get; set; } = AppRoles.All;

    /// <summary>The Admin cannot change their own role or disable themselves.</summary>
    public string? CurrentUserId { get; set; }
    public string? Search { get; set; }
    public string? RoleFilter { get; set; }
    public string? StatusFilter { get; set; }
}

public class AdminUserRowViewModel
{
    public string Id { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Role { get; set; } = AppRoles.Analyste;
    public DateTime CreatedAt { get; set; }
    public int DatasetCount { get; set; }
    public bool IsActive { get; set; } = true;
    public bool EmailConfirmed { get; set; }
    public DateTime? LastLoginAt { get; set; }
}

public class AdminRulesViewModel
{
    public List<RuleSettingRowViewModel> Rules { get; set; } = new();
}

/// <summary>One RuleSetting; the list is also the body of POST /Admin/Rules.</summary>
public class RuleSettingRowViewModel
{
    public int Id { get; set; }
    public string RuleKey { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Threshold { get; set; }

    /// <summary>Unit displayed next to the threshold: %, ×, months.</summary>
    public string? Unit { get; set; }
    public string Severity { get; set; } = InsightSeverities.Info;
    public bool IsEnabled { get; set; } = true;
}

public record AdminJobRow(int Id, int DatasetId, string DatasetName, string Owner, string JobType, string Status,
    DateTime CreatedAt, DateTime? StartedAt, DateTime? FinishedAt, string? Error, string CorrelationId);

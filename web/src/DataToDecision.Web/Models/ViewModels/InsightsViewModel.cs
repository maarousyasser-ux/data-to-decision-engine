namespace DataToDecision.Web.Models.ViewModels;

public static class InsightSeverities
{
    public const string High = "High";
    public const string Medium = "Medium";
    public const string Info = "Info";

    public static readonly string[] All = { High, Medium, Info };
}

public class InsightsViewModel
{
    public int? DatasetId { get; set; }
    public string? DatasetName { get; set; }

    /// <summary>All | High | Medium | Info — initial filter (query string ?severity=).</summary>
    public string Filter { get; set; } = "All";

    /// <summary>False for the Décideur when Mark as done is reserved to analysts.</summary>
    public bool CanMarkDone { get; set; } = true;

    public List<InsightItemViewModel> Insights { get; set; } = new();
    public List<NotEvaluatedRule> NotEvaluated { get; set; } = new();

    public int HighCount => Insights.Count(i => i.Severity == InsightSeverities.High && !i.IsDone);
    public int MediumCount => Insights.Count(i => i.Severity == InsightSeverities.Medium && !i.IsDone);
    public int InfoCount => Insights.Count(i => i.Severity == InsightSeverities.Info && !i.IsDone);
    public int DoneCount => Insights.Count(i => i.IsDone);
}

public class InsightItemViewModel
{
    public int Id { get; set; }
    public string RuleKey { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Severity { get; set; } = InsightSeverities.Info;
    public string Evidence { get; set; } = string.Empty;
    public string Recommendation { get; set; } = string.Empty;

    /// <summary>Open | Done.</summary>
    public string Status { get; set; } = "Open";
    public bool IsStale { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? DatasetName { get; set; }

    public bool IsDone => Status == "Done";
}

public record NotEvaluatedRule(string Title, string Reason, string? DatasetName);

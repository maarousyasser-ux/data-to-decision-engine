namespace DataToDecision.Web.Models.Entities;

public class Insight
{
    public int Id { get; set; }
    public int DatasetId { get; set; }
    public Dataset? Dataset { get; set; }

    public string RuleKey { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;

    /// <summary>High | Medium | Info.</summary>
    public string Severity { get; set; } = "Info";
    public string Evidence { get; set; } = string.Empty;
    public string Recommendation { get; set; } = string.Empty;

    /// <summary>Open | Done.</summary>
    public string Status { get; set; } = "Open";
    public DateTime? CompletedAt { get; set; }
    public string EvaluationStatus { get; set; } = "Evaluated";
    public string? NotEvaluatedReason { get; set; }
    public bool IsStale { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

namespace DataToDecision.Web.Models.Dto;

/// <summary>POST /insights</summary>
public class InsightsRequest
{
    public string FileRef { get; set; } = string.Empty;
    public Dictionary<string, string> Mapping { get; set; } = new();
    public List<RuleConfigDto> Rules { get; set; } = new();
    public bool OneRowPerOrder { get; set; }
}

public class RuleConfigDto
{
    public string RuleKey { get; set; } = string.Empty;
    public decimal Threshold { get; set; }
    public bool Enabled { get; set; } = true;
}

public class InsightsResponse
{
    public List<InsightDto> Insights { get; set; } = new();
}

public class InsightDto
{
    public string RuleKey { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;

    /// <summary>High | Medium | Info.</summary>
    public string Severity { get; set; } = "Info";
    public string Evidence { get; set; } = string.Empty;
    public string Recommendation { get; set; } = string.Empty;
    public string EvaluationStatus { get; set; } = "Evaluated";
    public string? NotEvaluatedReason { get; set; }
}

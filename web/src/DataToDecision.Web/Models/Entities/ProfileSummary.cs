namespace DataToDecision.Web.Models.Entities;

/// <summary>Global result of the profiling of the raw file (1–1 with Dataset).</summary>
public class ProfileSummary
{
    public int Id { get; set; }
    public int DatasetId { get; set; }
    public Dataset? Dataset { get; set; }

    public int MissingCells { get; set; }
    public decimal MissingPct { get; set; }
    public int DuplicateRows { get; set; }
    public int OutlierCount { get; set; }
    public int FormatIssues { get; set; }
    public int QualityScore { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

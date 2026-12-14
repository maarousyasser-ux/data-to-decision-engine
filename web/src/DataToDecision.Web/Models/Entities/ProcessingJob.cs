namespace DataToDecision.Web.Models.Entities;

public static class JobStatuses
{
    public const string Queued = "Queued";
    public const string Running = "Running";
    public const string Succeeded = "Succeeded";
    public const string Failed = "Failed";

    public static bool IsActive(string status) => status is Queued or Running;
}

/// <summary>One background treatment of a dataset (profiling, cleaning or recalculation).</summary>
public class ProcessingJob
{
    public int Id { get; set; }
    public int DatasetId { get; set; }
    public Dataset? Dataset { get; set; }
    public string JobType { get; set; } = string.Empty;
    public string Status { get; set; } = JobStatuses.Queued;
    public int ProgressPct { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }
    public string CorrelationId { get; set; } = Guid.NewGuid().ToString("N");
}

namespace DataToDecision.Web.Models.Entities;

public class Report
{
    public int Id { get; set; }
    public int DatasetId { get; set; }
    public Dataset? Dataset { get; set; }

    /// <summary>PDF | CSV | XLSX.</summary>
    public string Format { get; set; } = "PDF";

    /// <summary>Storage reference, e.g. "reports/….pdf".</summary>
    public string FilePath { get; set; } = string.Empty;
    public long FileSizeBytes { get; set; }

    public string? GeneratedByUserId { get; set; }
    public AppUser? GeneratedBy { get; set; }
    public DateTime GeneratedAt { get; set; } = DateTime.UtcNow;
}

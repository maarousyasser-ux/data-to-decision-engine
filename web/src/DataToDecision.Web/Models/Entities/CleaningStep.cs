namespace DataToDecision.Web.Models.Entities;

/// <summary>One entry of the cleaning log. Undo sets IsActive = false; the cleaned file is always
/// rebuilt from the raw file by replaying the active steps ordered by Order.</summary>
public class CleaningStep
{
    public int Id { get; set; }
    public int DatasetId { get; set; }
    public Dataset? Dataset { get; set; }

    public int Order { get; set; }

    /// <summary>Null for dataset-wide steps (duplicates).</summary>
    public string? ColumnName { get; set; }

    /// <summary>Strategy key, e.g. "fill_median", "dedupe_keep_first".</summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>Parameters as JSON, e.g. {"value":"0"}.</summary>
    public string? Parameters { get; set; }

    public int AffectedRows { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedBy { get; set; }
    public bool IsActive { get; set; } = true;
}

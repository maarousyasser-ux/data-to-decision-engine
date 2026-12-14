namespace DataToDecision.Web.Models.Entities;

public class ColumnProfile
{
    public int Id { get; set; }
    public int DatasetId { get; set; }
    public Dataset? Dataset { get; set; }

    /// <summary>Position of the column in the file (0-based), keeps the file order on screen.</summary>
    public int Position { get; set; }
    public string ColumnName { get; set; } = string.Empty;

    /// <summary>Date | Number | Category | Text.</summary>
    public string DetectedType { get; set; } = "Text";

    /// <summary>True when the user corrected the type by hand: sent back to the engine on re-profiling.</summary>
    public bool TypeOverridden { get; set; }

    public decimal MissingPct { get; set; }

    /// <summary>None | Missing | Duplicates | Outliers | Format.</summary>
    public string IssueType { get; set; } = "None";
    public string? IssueDetail { get; set; }
    public string? SuggestedFix { get; set; }

    /// <summary>Key of the suggested cleaning strategy (e.g. "fill_median").</summary>
    public string? SuggestedStrategy { get; set; }

    /// <summary>A few example values, JSON array (shown on the mapping screen).</summary>
    public int DistinctCount { get; set; }
    public string StatisticsJson { get; set; } = "{}";
    public string SampleValuesJson { get; set; } = "[]";
}
